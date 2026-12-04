namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Server.Documentation;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// The five per-record routes of one configuration collection (prompt profiles, subagents, hooks, commands, MCP
    /// servers, search providers): <c>GET</c> a page, <c>GET /{id}</c> with <c>ETag</c>, <c>POST</c> (201),
    /// <c>PUT /{id}</c> with <c>If-Match</c>, and <c>DELETE /{id}</c>. Every write is one locked change through the
    /// type's mutations service against the file as it is now, so concurrent writers never lose each other's records.
    /// A path <c>{id}</c> matches a record id, else a name.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    /// <typeparam name="TDocument">The file's document type.</typeparam>
    /// <typeparam name="TRecord">The record type.</typeparam>
    /// <typeparam name="TDto">The record's REST shape.</typeparam>
    internal sealed class ConfigRecordRoutes<TDocument, TRecord, TDto>
        where TDocument : class, new()
        where TRecord : class, IConfigRecord, new()
        where TDto : class, IRecordDto, new()
    {
        #region Private-Members

        private readonly string _BasePath;
        private readonly string _Noun;
        private readonly Func<EndpointChangeOriginEnum, ConfigRecordMutations<TDocument, TRecord>> _Mutations;
        private readonly Func<TRecord, TDto> _ToDto;
        private readonly Func<TDto, TRecord?, TRecord> _FromDto;
        private readonly ListPager<TDto> _Pager;
        private readonly RecordRouteDocs _Docs;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="basePath">The collection path, for example <c>/v3.0/api/prompts</c>.</param>
        /// <param name="noun">The record noun used in messages.</param>
        /// <param name="mutations">Creates the type's mutations service for an origin.</param>
        /// <param name="toDto">Maps a record to its REST shape (secrets masked); id and revision are filled in after.</param>
        /// <param name="fromDto">Maps a body to a record, given the stored record on replace (null on create) so blank secrets keep their stored value.</param>
        /// <param name="pager">Sorts and search fields for the list.</param>
        /// <param name="docs">The OpenAPI metadata.</param>
        internal ConfigRecordRoutes(
            string basePath,
            string noun,
            Func<EndpointChangeOriginEnum, ConfigRecordMutations<TDocument, TRecord>> mutations,
            Func<TRecord, TDto> toDto,
            Func<TDto, TRecord?, TRecord> fromDto,
            ListPager<TDto> pager,
            RecordRouteDocs docs)
        {
            _BasePath = basePath ?? throw new ArgumentNullException(nameof(basePath));
            _Noun = noun ?? throw new ArgumentNullException(nameof(noun));
            _Mutations = mutations ?? throw new ArgumentNullException(nameof(mutations));
            _ToDto = toDto ?? throw new ArgumentNullException(nameof(toDto));
            _FromDto = fromDto ?? throw new ArgumentNullException(nameof(fromDto));
            _Pager = pager ?? throw new ArgumentNullException(nameof(pager));
            _Docs = docs ?? throw new ArgumentNullException(nameof(docs));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Register the five routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        internal void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, _BasePath, RouteOperationEnum.Read, _Docs.List, ListAsync);
            routes.Add(HttpMethod.POST, _BasePath, RouteOperationEnum.Write, _Docs.Create, CreateAsync);
            routes.Add(HttpMethod.GET, _BasePath + "/{id}", RouteOperationEnum.Read, _Docs.Get, GetAsync);
            routes.Add(HttpMethod.PUT, _BasePath + "/{id}", RouteOperationEnum.Write, _Docs.Replace, ReplaceAsync);
            routes.Add(HttpMethod.DELETE, _BasePath + "/{id}", RouteOperationEnum.Write, _Docs.Delete, DeleteAsync);
        }

        /// <summary>
        /// The REST shape of a record, with its id and revision.
        /// </summary>
        /// <param name="record">The record.</param>
        /// <returns>The DTO.</returns>
        internal TDto Dto(TRecord record)
        {
            TDto dto = _ToDto(record);
            dto.Id = record.Id;
            dto.Revision = ConfigRecordMutations<TDocument, TRecord>.Revision(record);
            return dto;
        }

        #endregion

        #region Private-Methods

        private async Task ListAsync(HttpContextBase ctx)
        {
            List<TRecord> records = await _Mutations(Origin(ctx)).Store.LoadAsync(ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, _Pager.Page(ctx, records.Select(Dto))).ConfigureAwait(false);
        }

        private async Task GetAsync(HttpContextBase ctx)
        {
            List<TRecord> records = await _Mutations(Origin(ctx)).Store.LoadAsync(ctx.Token).ConfigureAwait(false);
            TDto dto = Dto(Find(records, Api.Path(ctx, "id")));
            if (dto.Revision != null) ctx.Response.Headers.Add("ETag", "\"" + dto.Revision + "\"");
            await Api.OkAsync(ctx, dto).ConfigureAwait(false);
        }

        private async Task CreateAsync(HttpContextBase ctx)
        {
            TDto body = Api.ReadJson<TDto>(ctx);
            TRecord record = _FromDto(body, null);
            record.Id = null;
            ConfigChangeSet<List<TRecord>> changes = await _Mutations(Origin(ctx)).AddAsync(record, ctx.Token).ConfigureAwait(false);
            // Records are appended, so the last one with the name is the new one (names need not be unique for hooks).
            TRecord? created = (changes.Saved ?? new List<TRecord>()).LastOrDefault(r => String.Equals(r.Name, record.Name, StringComparison.Ordinal));
            if (created == null) throw new ResourceNotFoundException("The " + _Noun + " was removed by another writer before the change could be read back.");
            await Api.CreatedAsync(ctx, Dto(created)).ConfigureAwait(false);
        }

        private async Task ReplaceAsync(HttpContextBase ctx)
        {
            TDto body = Api.ReadJson<TDto>(ctx);
            ConfigRecordMutations<TDocument, TRecord> mutations = _Mutations(Origin(ctx));
            TRecord prior = Find(await mutations.Store.LoadAsync(ctx.Token).ConfigureAwait(false), Api.Path(ctx, "id"));
            TRecord record = _FromDto(body, prior);
            ConfigChangeSet<List<TRecord>> changes = await mutations.ReplaceAsync(prior.Id!, record, Api.IfMatch(ctx), ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, Dto(Saved(changes, prior.Id))).ConfigureAwait(false);
        }

        private async Task DeleteAsync(HttpContextBase ctx)
        {
            ConfigRecordMutations<TDocument, TRecord> mutations = _Mutations(Origin(ctx));
            TRecord prior = Find(await mutations.Store.LoadAsync(ctx.Token).ConfigureAwait(false), Api.Path(ctx, "id"));
            await mutations.DeleteAsync(prior.Id!, Api.IfMatch(ctx), ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, Dto(prior)).ConfigureAwait(false);
        }

        private TRecord Find(List<TRecord> records, string idOrName)
        {
            TRecord? match = records.FirstOrDefault(r => String.Equals(r.Id, idOrName, StringComparison.Ordinal))
                ?? records.FirstOrDefault(r => String.Equals(r.Name, idOrName, StringComparison.OrdinalIgnoreCase));
            if (match == null || String.IsNullOrEmpty(match.Id)) throw new ResourceNotFoundException("No " + _Noun + " has the id or name '" + idOrName + "'.");
            return match;
        }

        private TRecord Saved(ConfigChangeSet<List<TRecord>> changes, string? id)
        {
            TRecord? saved = (changes.Saved ?? new List<TRecord>()).FirstOrDefault(r => String.Equals(r.Id, id, StringComparison.Ordinal));
            if (saved == null) throw new ResourceNotFoundException("The " + _Noun + " was removed by another writer before the change could be read back.");
            return saved;
        }

        private static EndpointChangeOriginEnum Origin(HttpContextBase ctx)
        {
            return Api.Context(ctx).IsRelayed ? EndpointChangeOriginEnum.Relay : EndpointChangeOriginEnum.Rest;
        }

        #endregion
    }
}
