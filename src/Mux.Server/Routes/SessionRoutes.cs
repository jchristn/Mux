namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core;
    using Mux.Core.Helpers;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over persisted sessions under <c>/v3.0/api/sessions</c>: a paged list, one transcript, create, replace,
    /// label and tag edits, export to Markdown or HTML (via <see cref="SessionExporter"/>), delete, and bulk delete.
    /// Session ids are path segments: <c>ses_</c> PrettyIds for sessions this server creates and the GUIDs older
    /// versions and other surfaces wrote.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class SessionRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/sessions";

        private readonly SessionStore _SessionStore;
        private readonly SessionManager _SessionManager;
        private readonly RunRegistry? _Runs;
        private readonly ListPager<SessionSummary> _Pager = new ListPager<SessionSummary>()
            .Sort("updatedUtc", s => s.UpdatedUtc).Sort("createdUtc", s => s.CreatedUtc).Sort("title", s => s.Title).Sort("messageCount", s => s.MessageCount)
            .Search(s => s.Title).Search(s => s.Id).Timestamp(s => s.UpdatedUtc);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="sessionStore">Session store.</param>
        /// <param name="runs">Optional run registry; when set, writes and deletes broadcast a conversation-list change so
        /// every surface refreshes its list.</param>
        /// <exception cref="ArgumentNullException">sessionStore is null.</exception>
        public SessionRoutes(SessionStore sessionStore, RunRegistry? runs = null)
        {
            _SessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
            _SessionManager = new SessionManager(_SessionStore);
            _Runs = runs;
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
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.SessionsApiDoc.List, ListAsync);
            routes.Add(HttpMethod.POST, Base, RouteOperationEnum.Write, Documentation.SessionsApiDoc.Create, CreateAsync);
            routes.Add(HttpMethod.POST, Base + "/delete", RouteOperationEnum.Write, Documentation.SessionsApiDoc.BulkDelete, BulkDeleteAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}", RouteOperationEnum.Read, Documentation.SessionsApiDoc.Detail, GetAsync);
            routes.Add(HttpMethod.PUT, Base + "/{id}", RouteOperationEnum.Write, Documentation.SessionsApiDoc.Put, ReplaceAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{id}", RouteOperationEnum.Write, Documentation.SessionsApiDoc.Delete, DeleteAsync);
            routes.Add(HttpMethod.PUT, Base + "/{id}/metadata", RouteOperationEnum.Write, Documentation.SessionsApiDoc.Metadata, MetadataAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}/export", RouteOperationEnum.Read, Documentation.SessionsApiDoc.Export, ExportAsync);
        }

        #endregion

        #region Private-Methods

        private async Task ListAsync(HttpContextBase ctx)
        {
            string? label = Api.DecodedQuery(ctx, "label");
            string? tag = Api.DecodedQuery(ctx, "tag");
            string? workingDirectory = Api.DecodedQuery(ctx, "workingDirectory");
            SessionTag? wantedTag = null;
            if (tag != null && (!SessionMetadataNormalizer.TryParseTag(tag, out wantedTag, out string? error) || wantedTag == null))
            {
                throw InvalidInputException.ForField("tag", "Invalid", error ?? "tag must be key:value.");
            }

            IReadOnlyList<SessionSnapshot> snapshots = await _SessionStore.ListAsync(ctx.Token).ConfigureAwait(false);
            IEnumerable<SessionSnapshot> matching = snapshots;
            if (label != null) matching = matching.Where(s => s.Labels.Any(l => String.Equals(l, label.Trim(), StringComparison.OrdinalIgnoreCase)));
            if (wantedTag != null) matching = matching.Where(s => s.Tags.Any(t => String.Equals(t.Key, wantedTag.Key, StringComparison.OrdinalIgnoreCase) && String.Equals(t.Value, wantedTag.Value, StringComparison.Ordinal)));
            if (workingDirectory != null) matching = matching.Where(s => String.Equals(s.WorkingDirectory, workingDirectory, StringComparison.Ordinal));
            List<SessionSummary> items = matching.OrderByDescending(s => s.UpdatedUtc).Select(SessionDtoMapper.ToSummary).ToList();
            await Api.OkAsync(ctx, _Pager.Page(ctx, items)).ConfigureAwait(false);
        }

        private async Task GetAsync(HttpContextBase ctx)
        {
            SessionSnapshot snapshot = await LoadAsync(ctx, Api.Path(ctx, "id")).ConfigureAwait(false);
            await Api.OkAsync(ctx, SessionDtoMapper.ToDetail(snapshot)).ConfigureAwait(false);
        }

        private async Task CreateAsync(HttpContextBase ctx)
        {
            SessionSaveRequest request = Api.ReadJson<SessionSaveRequest>(ctx);
            Validate(request);
            string id = String.IsNullOrWhiteSpace(request.Id) ? IdGenerator.NewId(Constants.SessionIdPrefix) : request.Id.Trim();
            if (await TryLoadAsync(id, ctx).ConfigureAwait(false) != null)
            {
                throw new ConflictException(ErrorCodes.Conflict, "A session with id '" + id + "' already exists.") { DetailCode = "Duplicate", Field = "id" };
            }

            SessionSnapshot snapshot = new SessionSnapshot { Id = id, CreatedUtc = DateTime.UtcNow };
            await SaveAsync(ctx, snapshot, request).ConfigureAwait(false);
            await Api.CreatedAsync(ctx, SessionDtoMapper.ToSummary(snapshot)).ConfigureAwait(false);
        }

        private async Task ReplaceAsync(HttpContextBase ctx)
        {
            SessionSnapshot snapshot = await LoadAsync(ctx, Api.Path(ctx, "id")).ConfigureAwait(false);
            SessionSaveRequest request = Api.ReadJson<SessionSaveRequest>(ctx);
            Validate(request);
            await SaveAsync(ctx, snapshot, request).ConfigureAwait(false);
            await Api.OkAsync(ctx, SessionDtoMapper.ToSummary(snapshot)).ConfigureAwait(false);
        }

        private async Task DeleteAsync(HttpContextBase ctx)
        {
            SessionSnapshot snapshot = await LoadAsync(ctx, Api.Path(ctx, "id")).ConfigureAwait(false);
            await _SessionStore.DeleteAsync(snapshot.Id, ctx.Token).ConfigureAwait(false);
            _Runs?.NotifySessionsChanged(snapshot.Id);
            await Api.OkAsync(ctx, SessionDtoMapper.ToSummary(snapshot)).ConfigureAwait(false);
        }

        private async Task BulkDeleteAsync(HttpContextBase ctx)
        {
            SessionDeleteRequest request = Api.ReadJson<SessionDeleteRequest>(ctx);
            if (request.Ids.Count == 0) throw InvalidInputException.Required("ids");
            int deleted = 0;
            foreach (string id in request.Ids.Where(i => !String.IsNullOrWhiteSpace(i)).Distinct(StringComparer.Ordinal))
            {
                if (await TryLoadAsync(id, ctx).ConfigureAwait(false) == null) continue;
                if (await _SessionStore.DeleteAsync(id, ctx.Token).ConfigureAwait(false))
                {
                    deleted++;
                    _Runs?.NotifySessionsChanged(id);
                }
            }

            await Api.OkAsync(ctx, new DeletedCountResponse { DeletedCount = deleted }).ConfigureAwait(false);
        }

        private async Task MetadataAsync(HttpContextBase ctx)
        {
            string id = (await LoadAsync(ctx, Api.Path(ctx, "id")).ConfigureAwait(false)).Id;
            SessionMetadataPatch patch = Api.ReadJson<SessionMetadataPatch>(ctx);
            foreach (SessionTagDto tag in patch.SetTags ?? new List<SessionTagDto>())
            {
                await _SessionManager.SetTagAsync(id, tag.Key, tag.Value, ctx.Token).ConfigureAwait(false);
            }

            foreach (string label in patch.AddLabels ?? new List<string>())
            {
                await _SessionManager.AddLabelAsync(id, label, ctx.Token).ConfigureAwait(false);
            }

            foreach (string label in patch.RemoveLabels ?? new List<string>())
            {
                await _SessionManager.RemoveLabelAsync(id, label, ctx.Token).ConfigureAwait(false);
            }

            foreach (string key in patch.RemoveTagKeys ?? new List<string>())
            {
                await _SessionManager.RemoveTagAsync(id, key, ctx.Token).ConfigureAwait(false);
            }

            SessionSnapshot updated = await LoadAsync(ctx, id).ConfigureAwait(false);
            _Runs?.NotifySessionsChanged(updated.Id);
            await Api.OkAsync(ctx, SessionDtoMapper.ToSummary(updated)).ConfigureAwait(false);
        }

        private async Task ExportAsync(HttpContextBase ctx)
        {
            string format = Api.Query(ctx, "format") ?? "md";
            if (!SessionExporter.TryNormalizeFormat(format, out string ext)) throw InvalidInputException.ForField("format", "Invalid", "format must be md or html.");
            SessionSnapshot snapshot = await LoadAsync(ctx, Api.Path(ctx, "id")).ConfigureAwait(false);
            string content = ext == "html" ? SessionExporter.ToHtml(snapshot) : SessionExporter.ToMarkdown(snapshot);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = (ext == "html" ? "text/html" : "text/markdown") + "; charset=utf-8";
            ctx.Response.Headers.Add("Content-Disposition", "attachment; filename=\"" + snapshot.Id + "." + ext + "\"");
            await ctx.Response.Send(content, ctx.Token).ConfigureAwait(false);
        }

        private async Task SaveAsync(HttpContextBase ctx, SessionSnapshot snapshot, SessionSaveRequest request)
        {
            string? firstUser = request.Messages.FirstOrDefault(m => String.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))?.Content;
            snapshot.Title = SessionTitleHelper.Normalize(String.IsNullOrWhiteSpace(request.Title) ? firstUser : request.Title, SessionTitleHelper.DefaultTitle);
            snapshot.EndpointName = request.EndpointName ?? String.Empty;
            snapshot.Model = request.Model ?? String.Empty;
            snapshot.UpdatedUtc = DateTime.UtcNow;
            snapshot.ConversationHistory = ChatMessageMapper.ToModelList(request.Messages);
            SessionDtoMapper.ApplyMetadata(snapshot, request.Labels, request.Tags);
            await _SessionStore.SaveAsync(snapshot, ctx.Token).ConfigureAwait(false);
            _Runs?.NotifyTranscriptChanged(snapshot.Id);
            _Runs?.NotifySessionsChanged(snapshot.Id);
        }

        private static void Validate(SessionSaveRequest request)
        {
            if (request.Messages == null || request.Messages.Count == 0)
            {
                throw InvalidInputException.ForField("messages", "Required", "A non-empty 'messages' array is required.");
            }
        }

        private async Task<SessionSnapshot> LoadAsync(HttpContextBase ctx, string id)
        {
            SessionSnapshot? snapshot = await TryLoadAsync(id, ctx).ConfigureAwait(false);
            if (snapshot == null) throw new ResourceNotFoundException("No session has id '" + id + "'.");
            return snapshot;
        }

        private async Task<SessionSnapshot?> TryLoadAsync(string id, HttpContextBase ctx)
        {
            try
            {
                return await _SessionStore.LoadAsync(id, ctx.Token).ConfigureAwait(false);
            }
            catch (ArgumentException)
            {
                // Not a valid file name, so no session can have it.
                return null;
            }
        }

        #endregion
    }
}
