namespace Mux.Server.Routes
{
    using System;
    using System.Globalization;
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
    /// The audit log routes under <c>/v3.0/api/audit</c>: list, read, delete one, and delete by filter (including
    /// <c>olderThanUtc</c>). Every delete is itself recorded as <c>audit.delete</c>, so the log shows it was trimmed.
    /// </summary>
    public sealed class AuditRoutes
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
        public AuditRoutes(ServerAdministration admin)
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
            routes.Add(HttpMethod.GET, "/v3.0/api/audit", RouteOperationEnum.Read, AdministrationApiDoc.AuditList, ListAsync);
            routes.Add(HttpMethod.DELETE, "/v3.0/api/audit", RouteOperationEnum.Admin, AdministrationApiDoc.AuditDeleteByFilter, DeleteByFilterAsync);
            routes.Add(HttpMethod.GET, "/v3.0/api/audit/{id}", RouteOperationEnum.Read, AdministrationApiDoc.AuditRead, ReadAsync);
            routes.Add(HttpMethod.DELETE, "/v3.0/api/audit/{id}", RouteOperationEnum.Admin, AdministrationApiDoc.AuditDelete, DeleteAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                AuditFilter filter = Filter(ctx);
                ListQuery query = AdminHttp.ParseListQuery(ctx, AuditStore.SortFields);
                PagedResult<AuditRecord> page = _Admin.Audit != null
                    ? await _Admin.Audit.Store.ListAsync(filter, query, ctx.Token).ConfigureAwait(false)
                    : new PagedResult<AuditRecord> { PageNumber = query.PageNumber, PageSize = query.PageSize };
                await AdminHttp.SendJsonAsync(ctx, 200, page).ConfigureAwait(false);
            });
        }

        private Task ReadAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                string id = AdminHttp.PathValue(ctx, "id");
                AuditRecord? record = _Admin.Audit == null ? null : await _Admin.Audit.Store.ReadAsync(id, ctx.Token).ConfigureAwait(false);
                if (record == null)
                {
                    await AdminHttp.SendErrorAsync(ctx, 404, AdminHttp.Error(ErrorCodes.NotFound, "No audit record has id '" + id + "'.", "id")).ConfigureAwait(false);
                    return;
                }

                await AdminHttp.SendJsonAsync(ctx, 200, record).ConfigureAwait(false);
            });
        }

        private Task DeleteAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                string id = AdminHttp.PathValue(ctx, "id");
                bool deleted = _Admin.Audit != null && await _Admin.Audit.Store.DeleteAsync(id, ctx.Token).ConfigureAwait(false);
                if (!deleted)
                {
                    await AdminHttp.SendErrorAsync(ctx, 404, AdminHttp.Error(ErrorCodes.NotFound, "No audit record has id '" + id + "'.", "id")).ConfigureAwait(false);
                    return;
                }

                await _Admin.Audit!.RecordAsync(AuditEventTypes.AuditDeleted, AuditRecorder.Success, ctx, "audit", id, null, ctx.Token).ConfigureAwait(false);
                await AdminHttp.SendJsonAsync(ctx, 204, null).ConfigureAwait(false);
            });
        }

        private Task DeleteByFilterAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                AuditFilter filter = Filter(ctx);
                int deleted = 0;
                if (_Admin.Audit != null)
                {
                    deleted = await _Admin.Audit.Store.DeleteByFilterAsync(filter, ctx.Token).ConfigureAwait(false);
                    await _Admin.Audit.RecordAsync(AuditEventTypes.AuditDeleted, AuditRecorder.Success, ctx, "audit", "deletedCount=" + deleted.ToString(CultureInfo.InvariantCulture), null, ctx.Token).ConfigureAwait(false);
                }

                await AdminHttp.SendJsonAsync(ctx, 200, new DeletedCountResponse { DeletedCount = deleted }).ConfigureAwait(false);
            });
        }

        private static AuditFilter Filter(HttpContextBase ctx)
        {
            AuditFilter filter = new AuditFilter
            {
                EventType = AdminHttp.Query(ctx, "eventType"),
                Result = AdminHttp.Query(ctx, "result"),
                SourceIp = AdminHttp.Query(ctx, "sourceIp"),
                RequestId = AdminHttp.Query(ctx, "requestId"),
                IsRelayed = AdminHttp.QueryBool(ctx, "isRelayed"),
                FromUtc = AdminHttp.QueryUtc(ctx, "fromUtc"),
                ToUtc = AdminHttp.QueryUtc(ctx, "toUtc") ?? AdminHttp.QueryUtc(ctx, "olderThanUtc")
            };
            if (filter.Result != null && filter.Result != AuditRecorder.Success && filter.Result != AuditRecorder.Failure && filter.Result != AuditRecorder.Denied)
            {
                throw new ApiValidationException("result", "InvalidValue", "result must be success, failure, or denied.");
            }

            AdminHttp.CheckRange(filter.FromUtc, filter.ToUtc);
            return filter;
        }

        #endregion
    }
}
