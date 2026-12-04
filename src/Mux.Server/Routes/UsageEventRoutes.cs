namespace Mux.Server.Routes
{
    using System;
    using System.Globalization;
    using System.Threading.Tasks;
    using Mux.Core.Telemetry;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over the recorded usage events (<c>/v3.0/api/usage/events</c>): a paged, filtered list, delete one, and
    /// delete every event a filter matches. With usage history turned off the list is empty and deletes find nothing.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class UsageEventRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/usage/events";
        private const int MaxPageSize = 500;
        private static readonly string[] _FilterNames = new string[] { "fromUtc", "toUtc", "range", "endpoint", "model", "session", "label", "tag", "callKind", "success" };

        private readonly UsageQueryService? _Query;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="query">The usage query service, or null when usage history is turned off.</param>
        public UsageEventRoutes(UsageQueryService? query)
        {
            _Query = query;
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
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.UsageApiDoc.Events, ListAsync);
            routes.Add(HttpMethod.DELETE, Base, RouteOperationEnum.Write, Documentation.UsageApiDoc.EventsDeleteByFilter, DeleteByFilterAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{id}", RouteOperationEnum.Write, Documentation.UsageApiDoc.EventsDelete, DeleteAsync);
        }

        #endregion

        #region Private-Methods

        private async Task ListAsync(HttpContextBase ctx)
        {
            int pageNumber = Math.Max(1, ListQueryParser.Int(ctx, "pageNumber") ?? 1);
            int pageSize = Math.Clamp(ListQueryParser.Int(ctx, "pageSize") ?? Models.ListQuery.DefaultPageSize, 1, MaxPageSize);
            UsageFilter filter = UsageFilterParser.Build(ctx);
            PagedResult<UsageEventRow> page = new PagedResult<UsageEventRow> { PageNumber = pageNumber, PageSize = pageSize };
            if (_Query != null)
            {
                UsageEventPage result = await _Query.GetEventsAsync(filter, pageNumber, pageSize, ctx.Token).ConfigureAwait(false);
                page.Items = result.Items;
                page.TotalCount = result.TotalCount;
            }

            await Api.OkAsync(ctx, page).ConfigureAwait(false);
        }

        private async Task DeleteAsync(HttpContextBase ctx)
        {
            string raw = Api.Path(ctx, "id");
            if (!Int64.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id))
            {
                throw InvalidInputException.ForField("id", "Invalid", "The usage event id '" + raw + "' is not an integer.");
            }

            if (_Query == null) throw new ResourceNotFoundException("No usage event has id '" + raw + "'.");

            int deleted = await _Query.DeleteEventAsync(id, ctx.Token).ConfigureAwait(false);
            if (deleted == 0) throw new ResourceNotFoundException("No usage event has id '" + raw + "'.");
            await Api.OkAsync(ctx, new DeletedCountResponse { DeletedCount = deleted }).ConfigureAwait(false);
        }

        private async Task DeleteByFilterAsync(HttpContextBase ctx)
        {
            bool filtered = false;
            foreach (string name in _FilterNames) filtered |= Api.Query(ctx, name) != null;
            if (!filtered) throw new InvalidInputException("Name at least one filter (fromUtc, toUtc, range, endpoint, model, session, label, tag, callKind, or success); use range=all to delete every event.") { DetailCode = "FilterRequired" };
            UsageFilter filter = UsageFilterParser.Build(ctx);
            int deleted = 0;
            if (_Query != null)
            {
                for (;;)
                {
                    UsageEventPage page = await _Query.GetEventsAsync(filter, 1, MaxPageSize, ctx.Token).ConfigureAwait(false);
                    int removed = 0;
                    foreach (UsageEventRow row in page.Items) removed += await _Query.DeleteEventAsync(row.Id, ctx.Token).ConfigureAwait(false);
                    deleted += removed;
                    if (page.Items.Count < MaxPageSize || removed == 0) break;
                }
            }

            await Api.OkAsync(ctx, new DeletedCountResponse { DeletedCount = deleted }).ConfigureAwait(false);
        }

        #endregion
    }
}
