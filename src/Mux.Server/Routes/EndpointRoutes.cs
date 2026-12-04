namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Utility;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using Mux.Server.Security;
    using WatsonWebserver.Core;

    /// <summary>
    /// The endpoint routes: a paged masked list, one record, per-record create, patch (with <c>If-Match</c>), delete,
    /// rename, make-default, duplicate, model warm-up and model listing, import, and the whole-file export (masked by
    /// default, raw on a separate audited route, D21). Every write is one locked change through
    /// <see cref="EndpointMutations"/> against the file as it is now, so concurrent writers never lose each other's
    /// changes (D7). Reads use the server's endpoint provider; a path <c>{id}</c> matches an endpoint id, else a name.
    /// </summary>
    public sealed class EndpointRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/endpoints";
        private readonly Func<List<EndpointConfig>> _EndpointsProvider;
        private readonly Action<string>? _Logger;
        private readonly Administration.ServerAdministration? _Admin;
        private readonly FailedAuthLimiter _ExportLimiter = new FailedAuthLimiter(5, TimeSpan.FromMinutes(1));
        private readonly ListPager<EndpointDto> _Pager = new ListPager<EndpointDto>()
            .Sort("name", e => e.Name)
            .Sort("adapterType", e => e.AdapterType)
            .Sort("model", e => e.Model)
            .Search(e => e.Name)
            .Search(e => e.Model)
            .Search(e => e.BaseUrl);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="endpointsProvider">Callback returning the configured endpoints.</param>
        /// <param name="logger">Optional log sink; the unmasked export writes a line to it.</param>
        /// <param name="admin">The server's administration state; the unmasked export writes an audit record through it. Null records none.</param>
        /// <exception cref="ArgumentNullException">endpointsProvider is null.</exception>
        public EndpointRoutes(Func<List<EndpointConfig>> endpointsProvider, Action<string>? logger = null, Administration.ServerAdministration? admin = null)
        {
            _Admin = admin;
            _EndpointsProvider = endpointsProvider ?? throw new ArgumentNullException(nameof(endpointsProvider));
            _Logger = logger;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.EndpointsApiDoc.List, ListAsync);
            routes.Add(HttpMethod.POST, Base, RouteOperationEnum.Write, Documentation.EndpointsApiDoc.Create, CreateAsync);
            routes.Add(HttpMethod.GET, Base + "/export", RouteOperationEnum.Read, Documentation.EndpointsApiDoc.Export, ExportAsync);
            routes.Add(HttpMethod.POST, Base + "/export/unmasked", RouteOperationEnum.Admin, Documentation.EndpointsApiDoc.ExportUnmasked, ExportUnmaskedAsync);
            routes.Add(HttpMethod.POST, Base + "/import", RouteOperationEnum.Write, Documentation.EndpointsApiDoc.Import, ImportAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}", RouteOperationEnum.Read, Documentation.EndpointsApiDoc.Get, GetAsync);
            routes.Add(HttpMethod.PATCH, Base + "/{id}", RouteOperationEnum.Write, Documentation.EndpointsApiDoc.Patch, PatchAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{id}", RouteOperationEnum.Write, Documentation.EndpointsApiDoc.Delete, DeleteAsync);
            routes.Add(HttpMethod.POST, Base + "/{id}/rename", RouteOperationEnum.Write, Documentation.EndpointsApiDoc.Rename, RenameAsync);
            routes.Add(HttpMethod.POST, Base + "/{id}/default", RouteOperationEnum.Write, Documentation.EndpointsApiDoc.SetDefault, SetDefaultAsync);
            routes.Add(HttpMethod.POST, Base + "/{id}/duplicate", RouteOperationEnum.Write, Documentation.EndpointsApiDoc.Duplicate, DuplicateAsync);
            routes.Add(HttpMethod.POST, Base + "/{id}/load", RouteOperationEnum.Execute, Documentation.EndpointsApiDoc.Load, LoadAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}/models", RouteOperationEnum.Read, Documentation.EndpointsApiDoc.Models, ModelsAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            string? name = Api.Query(ctx, "name");
            string? adapterType = Api.Query(ctx, "adapterType");
            bool? isDefault = ListQueryParser.Bool(ctx, "isDefault");
            IEnumerable<EndpointDto> items = _EndpointsProvider().Select(EndpointDtoMapper.ToDto);
            if (name != null) items = items.Where(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            if (adapterType != null) items = items.Where(e => string.Equals(e.AdapterType, adapterType, StringComparison.OrdinalIgnoreCase));
            if (isDefault.HasValue) items = items.Where(e => e.IsDefault == isDefault.Value);
            return Api.OkAsync(ctx, _Pager.Page(ctx, items));
        }

        private Task GetAsync(HttpContextBase ctx)
        {
            EndpointConfig endpoint = Find(_EndpointsProvider(), Api.Path(ctx, "id"));
            EndpointDto dto = EndpointDtoMapper.ToDto(endpoint);
            if (dto.Revision != null) ctx.Response.Headers.Add("ETag", "\"" + dto.Revision + "\"");
            return Api.OkAsync(ctx, dto);
        }

        private async Task CreateAsync(HttpContextBase ctx)
        {
            EndpointConfig config = EndpointDtoMapper.FromCreate(Api.ReadJson<EndpointDto>(ctx));
            EndpointChangeSet changes = await Mutations(ctx).AddAsync(config, ctx.Token).ConfigureAwait(false);

            // A default endpoint demotes the previous one, so the change set names two endpoints; names are unique.
            EndpointConfig? created = changes.Endpoints.FirstOrDefault(e => string.Equals(e.Name, config.Name, StringComparison.OrdinalIgnoreCase));
            await Api.CreatedAsync(ctx, Saved(changes, created?.Id)).ConfigureAwait(false);
        }

        private async Task PatchAsync(HttpContextBase ctx)
        {
            EndpointPatchRequest request = Api.ReadJson<EndpointPatchRequest>(ctx);
            EndpointMutations mutations = Mutations(ctx);
            EndpointConfig prior = Find(mutations.Store.Load(), Api.Path(ctx, "id"));
            EndpointPatch patch = EndpointDtoMapper.ToPatch(request, prior);
            EndpointChangeSet changes = await mutations.PatchAsync(prior.Id!, patch, Api.IfMatch(ctx), ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, Saved(changes, prior.Id)).ConfigureAwait(false);
        }

        private async Task DeleteAsync(HttpContextBase ctx)
        {
            string? scope = Api.Query(ctx, "scope");
            if (scope != null && !scope.Equals("here", StringComparison.OrdinalIgnoreCase) && !scope.Equals("everywhere", StringComparison.OrdinalIgnoreCase))
            {
                throw InvalidInputException.ForField("scope", "Invalid", "scope must be 'here' or 'everywhere'.");
            }

            EndpointMutations mutations = Mutations(ctx);
            EndpointConfig prior = Find(mutations.Store.Load(), Api.Path(ctx, "id"));
            await mutations.DeleteAsync(prior.Id!, Api.IfMatch(ctx), ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, EndpointDtoMapper.ToDto(prior)).ConfigureAwait(false);
        }

        private Task RenameAsync(HttpContextBase ctx)
        {
            EndpointNameRequest body = Api.ReadJson<EndpointNameRequest>(ctx);
            if (String.IsNullOrWhiteSpace(body.Name)) throw InvalidInputException.Required("name");
            EndpointMutations mutations = Mutations(ctx);
            EndpointConfig prior = Find(mutations.Store.Load(), Api.Path(ctx, "id"));
            EndpointChangeSet changes = mutations.Rename(prior.Id!, body.Name.Trim(), Api.IfMatch(ctx));
            return Api.OkAsync(ctx, Saved(changes, prior.Id));
        }

        private Task SetDefaultAsync(HttpContextBase ctx)
        {
            EndpointMutations mutations = Mutations(ctx);
            EndpointConfig prior = Find(mutations.Store.Load(), Api.Path(ctx, "id"));
            EndpointChangeSet changes = mutations.SetDefault(prior.Id!);
            return Api.OkAsync(ctx, Saved(changes, prior.Id));
        }

        private Task DuplicateAsync(HttpContextBase ctx)
        {
            EndpointNameRequest body = Api.ReadJson<EndpointNameRequest>(ctx);
            EndpointMutations mutations = Mutations(ctx);
            EndpointConfig prior = Find(mutations.Store.Load(), Api.Path(ctx, "id"));
            EndpointChangeSet changes = mutations.Duplicate(prior.Id!, String.IsNullOrWhiteSpace(body.Name) ? null : body.Name.Trim());
            string? created = changes.EndpointIds.FirstOrDefault(id => !String.Equals(id, prior.Id, StringComparison.Ordinal));
            return Api.CreatedAsync(ctx, Saved(changes, created));
        }

        private async Task ImportAsync(HttpContextBase ctx)
        {
            EndpointImportRequest body = Api.ReadJson<EndpointImportRequest>(ctx);
            if (String.IsNullOrWhiteSpace(body.Source)) throw InvalidInputException.Required("source");
            if (body.Models == null || body.Models.Count == 0) throw InvalidInputException.Required("models");

            // Cloning happens here, not in the client, so the copies keep the source's stored key and headers.
            EndpointMutations mutations = Mutations(ctx);
            List<EndpointConfig> all = await mutations.Store.LoadAsync(ctx.Token).ConfigureAwait(false);
            EndpointConfig source = Find(all, body.Source);
            List<EndpointConfig> created = EndpointModelImport.CreateEndpoints(source, body.Models, all);
            List<EndpointDto> items = new List<EndpointDto>();
            if (created.Count > 0)
            {
                EndpointChangeSet changes = mutations.Import(created);
                HashSet<string> ids = new HashSet<string>(changes.EndpointIds, StringComparer.Ordinal);
                items = changes.Endpoints.Where(e => e.Id != null && ids.Contains(e.Id)).Select(EndpointDtoMapper.ToDto).ToList();
            }

            await Api.CreatedAsync(ctx, new PagedResult<EndpointDto> { Items = items, PageNumber = 1, PageSize = Math.Max(1, items.Count), TotalCount = items.Count }).ConfigureAwait(false);
        }

        private async Task LoadAsync(HttpContextBase ctx)
        {
            EndpointConfig endpoint = Find(_EndpointsProvider(), Api.Path(ctx, "id"));
            bool ignoreCert = false;
            try { ignoreCert = SettingsLoader.LoadSettings().IgnoreCertErrors; } catch (Exception) { }
            ModelLoadResult result = await LlmClient.LoadModelAsync(endpoint, ignoreCert, ctx.Token).ConfigureAwait(false);
            if (!result.Success && !result.Reachable) throw new UpstreamException(ErrorCodes.UpstreamError, "The endpoint could not be reached: " + (result.Error ?? "no response") + ".");
            await Api.OkAsync(ctx, new ModelLoadReply { Ok = result.Success, Reachable = result.Reachable, Error = result.Error }).ConfigureAwait(false);
        }

        private async Task ModelsAsync(HttpContextBase ctx)
        {
            EndpointConfig endpoint = Find(_EndpointsProvider(), Api.Path(ctx, "id"));
            bool ignoreCert = false;
            try { ignoreCert = SettingsLoader.LoadSettings().IgnoreCertErrors; } catch (Exception) { }

            // Asks the endpoint's backend which models its credentials can use; Vertex has no listing API and reports
            // models_not_supported, which is answered like any other upstream failure.
            using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.Token))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(30));
                EndpointModelListResult result = await EndpointModelLister.ListModelsAsync(endpoint, ignoreCert, cts.Token).ConfigureAwait(false);
                if (!result.Success)
                {
                    throw new UpstreamException(ErrorCodes.UpstreamError, String.IsNullOrEmpty(result.ErrorMessage) ? "The endpoint could not list its models." : result.ErrorMessage)
                    {
                        DetailCode = String.IsNullOrEmpty(result.ErrorCode) ? null : result.ErrorCode
                    };
                }

                await Api.OkAsync(ctx, new EndpointModelsDto
                {
                    Id = endpoint.Id,
                    Name = endpoint.Name,
                    AdapterType = endpoint.AdapterType.ToKebab(),
                    ConfiguredModel = endpoint.Model,
                    Success = true,
                    Models = result.Models
                }).ConfigureAwait(false);
            }
        }

        private async Task ExportAsync(HttpContextBase ctx)
        {
            List<EndpointConfig> endpoints = await Store().LoadAsync(ctx.Token).ConfigureAwait(false);
            await SendFileAsync(ctx, EndpointDtoMapper.ToExport(endpoints, true)).ConfigureAwait(false);
        }

        private async Task ExportUnmaskedAsync(HttpContextBase ctx)
        {
            RequestContext rc = Api.Context(ctx);
            int retry = _ExportLimiter.RetryAfterSeconds(rc.SourceAddress);
            if (retry > 0) throw new RateLimitedException(retry, "The unmasked export is limited to 5 calls a minute. Retry after " + retry + " seconds.");
            _ExportLimiter.RecordFailure(rc.SourceAddress);
            List<EndpointConfig> endpoints = await Store().LoadAsync(ctx.Token).ConfigureAwait(false);
            _Logger?.Invoke("[MuxServer] audit: endpoints exported unmasked (" + endpoints.Count + " endpoints) by " + rc.Principal + " from " + rc.SourceAddress + (rc.IsRelayed ? " through Mux Cloud" : string.Empty) + ", request " + rc.RequestId);
            if (_Admin?.Audit != null)
            {
                await _Admin.Audit.RecordAsync(Administration.AuditEventTypes.EndpointsExportedUnmasked, Administration.AuditRecorder.Success, ctx, "endpoints", endpoints.Count + " endpoints", null, ctx.Token).ConfigureAwait(false);
            }

            await SendFileAsync(ctx, EndpointDtoMapper.ToExport(endpoints, false)).ConfigureAwait(false);
        }

        private static async Task SendFileAsync(HttpContextBase ctx, string json)
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers.Add("Cache-Control", "no-store");
            ctx.Response.Headers.Add("Content-Disposition", "attachment; filename=\"" + EndpointStore.FileName + "\"");
            await ctx.Response.Send(json, ctx.Token).ConfigureAwait(false);
        }

        private static EndpointStore Store()
        {
            return new EndpointStore(SettingsLoader.GetConfigDirectory());
        }

        private static EndpointMutations Mutations(HttpContextBase ctx)
        {
            EndpointChangeOriginEnum origin = Api.Context(ctx).IsRelayed ? EndpointChangeOriginEnum.Relay : EndpointChangeOriginEnum.Rest;
            return new EndpointMutations(Store(), origin);
        }

        private static EndpointConfig Find(List<EndpointConfig> endpoints, string idOrName)
        {
            EndpointConfig? match = endpoints.FirstOrDefault(e => string.Equals(e.Id, idOrName, StringComparison.Ordinal))
                ?? endpoints.FirstOrDefault(e => string.Equals(e.Name, idOrName, StringComparison.OrdinalIgnoreCase));
            if (match == null) throw new ResourceNotFoundException("No endpoint has the id or name '" + idOrName + "'.");
            return match;
        }

        private static EndpointDto Saved(EndpointChangeSet changes, string? id)
        {
            EndpointConfig? saved = changes.Endpoints.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
            if (saved == null) throw new ResourceNotFoundException("The endpoint was removed by another writer before the change could be read back.");
            return EndpointDtoMapper.ToDto(saved);
        }

        #endregion
    }
}
