namespace Mux.Server.Routes
{
    using System;
    using System.Threading.Tasks;
    using Mux.Server.Administration;
    using Mux.Server.Documentation;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver;
    using WatsonWebserver.Core;
    using WatsonWebserver.Core.OpenApi;

    /// <summary>
    /// The five request history routes: list, summary, read, delete, and delete by filter, under
    /// <c>/v3.0/api/request-history</c>. When request history is off (<c>rest.requestHistory.enabled</c> false) or
    /// <c>requests.db</c> is unavailable, lists are empty pages and summaries have empty buckets.
    /// </summary>
    public sealed class RequestHistoryRoutes
    {
        #region Private-Members

        private readonly ServerAdministration _Admin;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="admin">The server's administration state.</param>
        /// <exception cref="ArgumentNullException">admin is null.</exception>
        public RequestHistoryRoutes(ServerAdministration admin)
        {
            _Admin = admin ?? throw new ArgumentNullException(nameof(admin));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register the routes (authenticated, in the route table).
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, "/v3.0/api/request-history", RouteOperationEnum.Read, AdministrationApiDoc.RequestHistoryList, ListAsync);
            routes.Add(HttpMethod.GET, "/v3.0/api/request-history/summary", RouteOperationEnum.Read, AdministrationApiDoc.RequestHistorySummary, SummaryAsync);
            routes.Add(HttpMethod.DELETE, "/v3.0/api/request-history", RouteOperationEnum.Admin, AdministrationApiDoc.RequestHistoryDeleteByFilter, DeleteByFilterAsync);
            routes.Add(HttpMethod.GET, "/v3.0/api/request-history/{id}", RouteOperationEnum.Read, AdministrationApiDoc.RequestHistoryRead, ReadAsync);
            routes.Add(HttpMethod.DELETE, "/v3.0/api/request-history/{id}", RouteOperationEnum.Admin, AdministrationApiDoc.RequestHistoryDelete, DeleteAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                RequestHistoryFilter filter = Filter(ctx);
                ListQuery query = AdminHttp.ParseListQuery(ctx, RequestHistoryStore.SortFields);
                PagedResult<RequestHistoryEntry> page = _Admin.RequestHistory != null && _Admin.Running.RequestHistory.Enabled
                    ? await _Admin.RequestHistory.ListAsync(filter, query, ctx.Token).ConfigureAwait(false)
                    : new PagedResult<RequestHistoryEntry> { PageNumber = query.PageNumber, PageSize = query.PageSize };
                await AdminHttp.SendJsonAsync(ctx, 200, page).ConfigureAwait(false);
            });
        }

        private Task SummaryAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                RequestHistoryFilter filter = Filter(ctx);
                DateTime to = filter.ToUtc ?? DateTime.UtcNow;
                DateTime from = filter.FromUtc ?? to.AddHours(-24);
                AdminHttp.CheckRange(from, to);
                int bucket = AdminHttp.QueryInt(ctx, "bucketMinutes") ?? 60;
                if (bucket < 1 || bucket > 10080) throw new ApiValidationException("bucketMinutes", "OutOfRange", "bucketMinutes must be between 1 and 10080.");
                if ((to - from).TotalMinutes / bucket > 2000) throw new ApiValidationException("bucketMinutes", "OutOfRange", "The range holds more than 2000 buckets; widen bucketMinutes or narrow the range.");
                RequestHistorySummary summary;
                if (_Admin.RequestHistory != null && _Admin.Running.RequestHistory.Enabled)
                {
                    summary = await _Admin.RequestHistory.SummarizeAsync(filter, from, to, bucket, ctx.Token).ConfigureAwait(false);
                }
                else
                {
                    summary = EmptySummary(from, to, bucket);
                }

                await AdminHttp.SendJsonAsync(ctx, 200, summary).ConfigureAwait(false);
            });
        }

        private Task ReadAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                string id = AdminHttp.PathValue(ctx, "id");
                RequestHistoryEntry? entry = _Admin.RequestHistory == null ? null : await _Admin.RequestHistory.ReadAsync(id, ctx.Token).ConfigureAwait(false);
                if (entry == null)
                {
                    await AdminHttp.SendErrorAsync(ctx, 404, AdminHttp.Error(ErrorCodes.NotFound, "No request history entry has id '" + id + "'.", "id")).ConfigureAwait(false);
                    return;
                }

                await AdminHttp.SendJsonAsync(ctx, 200, entry).ConfigureAwait(false);
            });
        }

        private Task DeleteAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                string id = AdminHttp.PathValue(ctx, "id");
                bool deleted = _Admin.RequestHistory != null && await _Admin.RequestHistory.DeleteAsync(id, ctx.Token).ConfigureAwait(false);
                if (!deleted)
                {
                    await AdminHttp.SendErrorAsync(ctx, 404, AdminHttp.Error(ErrorCodes.NotFound, "No request history entry has id '" + id + "'.", "id")).ConfigureAwait(false);
                    return;
                }

                await AdminHttp.SendJsonAsync(ctx, 204, null).ConfigureAwait(false);
            });
        }

        private Task DeleteByFilterAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                RequestHistoryFilter filter = Filter(ctx);
                int deleted = _Admin.RequestHistory == null ? 0 : await _Admin.RequestHistory.DeleteByFilterAsync(filter, ctx.Token).ConfigureAwait(false);
                await AdminHttp.SendJsonAsync(ctx, 200, new DeletedCountResponse { DeletedCount = deleted }).ConfigureAwait(false);
            });
        }

        private static RequestHistoryFilter Filter(HttpContextBase ctx)
        {
            RequestHistoryFilter filter = new RequestHistoryFilter
            {
                Method = AdminHttp.Query(ctx, "method"),
                StatusCode = AdminHttp.QueryInt(ctx, "statusCode"),
                StatusMin = AdminHttp.QueryInt(ctx, "statusMin"),
                StatusMax = AdminHttp.QueryInt(ctx, "statusMax"),
                Failed = AdminHttp.QueryBool(ctx, "failed"),
                PathContains = AdminHttp.Query(ctx, "pathContains"),
                RequestId = AdminHttp.Query(ctx, "requestId"),
                IsRelayed = AdminHttp.QueryBool(ctx, "isRelayed"),
                MinDurationMs = AdminHttp.QueryDouble(ctx, "minDurationMs"),
                MaxDurationMs = AdminHttp.QueryDouble(ctx, "maxDurationMs"),
                FromUtc = AdminHttp.QueryUtc(ctx, "fromUtc"),
                ToUtc = AdminHttp.QueryUtc(ctx, "toUtc") ?? AdminHttp.QueryUtc(ctx, "olderThanUtc")
            };
            AdminHttp.CheckRange(filter.FromUtc, filter.ToUtc);
            return filter;
        }

        private static RequestHistorySummary EmptySummary(DateTime from, DateTime to, int bucketMinutes)
        {
            RequestHistorySummary summary = new RequestHistorySummary { FromUtc = from, ToUtc = to, BucketMinutes = bucketMinutes };
            for (DateTime start = from; start < to && summary.Buckets.Count < 2000; start = start.AddMinutes(bucketMinutes))
            {
                summary.Buckets.Add(new RequestHistoryBucket { BucketStartUtc = start, BucketEndUtc = start.AddMinutes(bucketMinutes) });
            }

            return summary;
        }

        #endregion
    }
}
