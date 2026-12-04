namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the administration operations: request history (tag <c>Request History</c>), the
    /// audit log (tag <c>Audit</c>), and settings administration and restart (tag <c>Settings</c>). Every error answer is
    /// an <c>ErrorResponse</c>, and every list is a <c>Page</c>.
    /// </summary>
    public static class AdministrationApiDoc
    {
        #region Public-Members

        /// <summary>The tag of the request history operations.</summary>
        public const string RequestHistoryTag = "Request History";

        /// <summary>The tag of the audit operations.</summary>
        public const string AuditTag = "Audit";

        /// <summary>Metadata for <c>GET /v3.0/api/request-history</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> RequestHistoryList = m => WithHistoryFilters(WithPaging(Sec(Init(m, RequestHistoryTag,
            "List recorded requests",
            "One page of recorded calls to this server, newest first, without headers or bodies. Empty when request history is off (`rest.requestHistory.enabled`). `sortBy` is one of `createdUtc`, `durationMs`, `statusCode`, `method`, `path`.",
            operationId: "listRequestHistory"))))
            .WithResponse(200, OpenApiResponseMetadata.Json("One page.", PageOf("RequestHistoryEntry")))
            .WithResponse(400, Error("A query parameter is invalid."))
            .WithResponse(401, Error("Authentication required."));

        /// <summary>Metadata for <c>GET /v3.0/api/request-history/summary</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> RequestHistorySummary = m => WithHistoryFilters(Sec(Init(m, RequestHistoryTag,
            "Summarize recorded requests",
            "Success and failure counts and mean duration per time bucket. Every bucket of the range is returned, empty ones included. `fromUtc` defaults to 24 hours before `toUtc`, `toUtc` to now, and `bucketMinutes` (1-10080) to 60; a range is at most 2000 buckets.",
            operationId: "summarizeRequestHistory")))
            .WithParameter(Query("bucketMinutes", "Bucket width in minutes, 1-10080. Default 60.", false, M.Integer()))
            .WithResponse(200, Ok("RequestHistorySummary"))
            .WithResponse(400, Error("A query parameter is invalid."))
            .WithResponse(401, Error("Authentication required."));

        /// <summary>Metadata for <c>GET /v3.0/api/request-history/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> RequestHistoryRead = m => Sec(Init(m, RequestHistoryTag,
            "Read a recorded request",
            "One recorded call with its headers (credentials redacted) and bodies (truncated to `rest.requestHistory.maxBodyBytes`; never stored for routes that carry secrets or conversation content).",
            operationId: "getRequestHistoryEntry"))
            .WithParameter(OpenApiParameterMetadata.Path("id", "The entry id (`rqh_...`).", M.String()))
            .WithResponse(200, Ok("RequestHistoryEntry"))
            .WithResponse(401, Error("Authentication required."))
            .WithResponse(404, Error("No entry has the id."));

        /// <summary>Metadata for <c>DELETE /v3.0/api/request-history/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> RequestHistoryDelete = m => Sec(Init(m, RequestHistoryTag,
            "Delete a recorded request",
            "Deletes one entry. Answers 204 with no body.",
            operationId: "deleteRequestHistoryEntry"))
            .WithParameter(OpenApiParameterMetadata.Path("id", "The entry id (`rqh_...`).", M.String()))
            .WithResponse(204, new OpenApiResponseMetadata { Description = "Deleted." })
            .WithResponse(401, Error("Authentication required."))
            .WithResponse(404, Error("No entry has the id."));

        /// <summary>Metadata for <c>DELETE /v3.0/api/request-history</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> RequestHistoryDeleteByFilter = m => WithHistoryFilters(Sec(Init(m, RequestHistoryTag,
            "Delete recorded requests by filter",
            "Deletes every entry the filters match (all entries when none is given). `olderThanUtc` is accepted for `toUtc`.",
            operationId: "deleteRequestHistory")))
            .WithParameter(Query("olderThanUtc", "Delete entries before this time (UTC, ISO 8601). Same as toUtc.", false))
            .WithResponse(200, Ok("DeletedCountResponse"))
            .WithResponse(400, Error("A query parameter is invalid."))
            .WithResponse(401, Error("Authentication required."));

        /// <summary>Metadata for <c>GET /v3.0/api/audit</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> AuditList = m => WithAuditFilters(WithPaging(Sec(Init(m, AuditTag,
            "List audit records",
            "One page of security-relevant events, newest first: sign-ins and sign-outs, failed authentication and denials, key and settings changes, restarts, Mux Cloud sign-in and sign-out, and endpoint sync changes. `sortBy` is one of `createdUtc`, `eventType`, `result`, `statusCode`.",
            operationId: "listAudit"))))
            .WithResponse(200, OpenApiResponseMetadata.Json("One page.", PageOf("AuditRecord")))
            .WithResponse(400, Error("A query parameter is invalid."))
            .WithResponse(401, Error("Authentication required."));

        /// <summary>Metadata for <c>GET /v3.0/api/audit/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> AuditRead = m => Sec(Init(m, AuditTag,
            "Read an audit record",
            "One audit record.",
            operationId: "getAuditRecord"))
            .WithParameter(OpenApiParameterMetadata.Path("id", "The record id (`aud_...`).", M.String()))
            .WithResponse(200, Ok("AuditRecord"))
            .WithResponse(401, Error("Authentication required."))
            .WithResponse(404, Error("No record has the id."));

        /// <summary>Metadata for <c>DELETE /v3.0/api/audit/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> AuditDelete = m => Sec(Init(m, AuditTag,
            "Delete an audit record",
            "Deletes one record and records an `audit.delete` event naming it. Answers 204 with no body.",
            operationId: "deleteAuditRecord"))
            .WithParameter(OpenApiParameterMetadata.Path("id", "The record id (`aud_...`).", M.String()))
            .WithResponse(204, new OpenApiResponseMetadata { Description = "Deleted." })
            .WithResponse(401, Error("Authentication required."))
            .WithResponse(404, Error("No record has the id."));

        /// <summary>Metadata for <c>DELETE /v3.0/api/audit</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> AuditDeleteByFilter = m => WithAuditFilters(Sec(Init(m, AuditTag,
            "Delete audit records by filter",
            "Deletes every record the filters match (all records when none is given), then records an `audit.delete` event with the count. `olderThanUtc` is accepted for `toUtc`.",
            operationId: "deleteAudit")))
            .WithParameter(Query("olderThanUtc", "Delete records before this time (UTC, ISO 8601). Same as toUtc.", false))
            .WithResponse(200, Ok("DeletedCountResponse"))
            .WithResponse(400, Error("A query parameter is invalid."))
            .WithResponse(401, Error("Authentication required."));

        /// <summary>Metadata for <c>GET /v3.0/api/settings/fields</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SettingsFields = m => Sec(Init(m, ApiDocTags.Settings,
            "Settings field metadata",
            "Every administrable setting with its current value (secrets masked as `(set)` or `(not set)`), type, range or allowed values, default, whether a change applies live or after a restart, whether an environment variable overrides it, and whether a saved change is waiting for a restart.",
            operationId: "getSettingsFields"))
            .WithResponse(200, Ok("SettingsFieldsResponse"))
            .WithResponse(401, Error("Authentication required."));

        /// <summary>Metadata for <c>PATCH /v3.0/api/settings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SettingsPatch = m => Sec(Init(m, ApiDocTags.Settings,
            "Change settings",
            "A partial `settings.json`-shaped object (for example `{ \"rest\": { \"requestHistory\": { \"retentionDays\": 14 } } }`). Only the named fields change. Every field is validated first; when any is invalid nothing is saved and the answer is 400 with one `errors` entry per field (`UnknownSetting`, `InvalidType`, `OutOfRange`, `InvalidValue`, `Required`, `EnvironmentOverridden`, `ReadOnly`). A secret sent as `(set)`, `(not set)`, or null is left unchanged. Each change is audited (`settings.update`, and `auth.key_changed` for `rest.apiKey`) with the paths, never the values.",
            operationId: "patchSettings"))
            .WithRequestBody(new OpenApiRequestBodyMetadata { Description = "The fields to change.", Required = true, Content = new Dictionary<string, OpenApiMediaTypeMetadata> { ["application/json"] = new OpenApiMediaTypeMetadata { Schema = new M { Type = "object", Description = "A partial settings.json object." } } } })
            .WithResponse(200, Ok("SettingsUpdateResponse"))
            .WithResponse(400, Error("One or more fields are invalid; see errors."))
            .WithResponse(401, Error("Authentication required."))
            .WithResponse(409, Error("SettingsNotWritable: settings.json could not be written."));

        /// <summary>Metadata for <c>POST /v3.0/api/restart</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Restart = m => Sec(Init(m, ApiDocTags.Settings,
            "Restart the server",
            "Asks the host to restart this server so restart-required settings take effect. Answers 202 first; the restart follows a moment later. The tray agent and the desktop app restart their embedded server; `mux serve` stops its server and starts it again in the same process. A host that cannot restart answers 409 `RestartUnavailable`. Audited as `server.restart`.",
            operationId: "restartServer"))
            .WithResponse(202, Ok("RestartResponse"))
            .WithResponse(401, Error("Authentication required."))
            .WithResponse(409, Error("RestartUnavailable: this host cannot restart the server."));

        #endregion

        #region Private-Methods

        private static OpenApiResponseMetadata Error(string description) => OpenApiResponseMetadata.Json(description, Ref("ErrorResponse"));

        private static M PageOf(string itemSchema) => new M
        {
            Type = "object",
            Description = "One page of a collection.",
            Properties = new Dictionary<string, M>
            {
                ["items"] = M.CreateArray(Ref(itemSchema)),
                ["pageNumber"] = Pint("The 1-based page number."),
                ["pageSize"] = Pint("The page size."),
                ["totalCount"] = Pint("Items matching across every page.", "int64"),
                ["totalPages"] = Pint("Pages at this page size.", "int64")
            }
        };

        private static OpenApiRouteMetadata WithPaging(OpenApiRouteMetadata m)
        {
            return m
                .WithParameter(Query("pageNumber", "1-based page number. Default 1.", false, M.Integer()))
                .WithParameter(Query("pageSize", "Page size, 1-1000. Default 25.", false, M.Integer()))
                .WithParameter(Query("sortBy", "Sort field. Default createdUtc.", false))
                .WithParameter(Query("sortDir", "asc or desc. Default desc.", false));
        }

        private static OpenApiRouteMetadata WithHistoryFilters(OpenApiRouteMetadata m)
        {
            return m
                .WithParameter(Query("method", "HTTP method.", false))
                .WithParameter(Query("statusCode", "Exact status code.", false, M.Integer()))
                .WithParameter(Query("statusMin", "Lowest status code, inclusive.", false, M.Integer()))
                .WithParameter(Query("statusMax", "Highest status code, inclusive.", false, M.Integer()))
                .WithParameter(Query("failed", "true for statuses of 400 and above, false for below.", false, M.Boolean()))
                .WithParameter(Query("pathContains", "A substring of the path, case-insensitive.", false))
                .WithParameter(Query("requestId", "The exact X-Request-Id.", false))
                .WithParameter(Query("isRelayed", "true for Mux Cloud relayed calls, false for local ones.", false, M.Boolean()))
                .WithParameter(Query("minDurationMs", "Shortest duration in milliseconds.", false, M.Number()))
                .WithParameter(Query("maxDurationMs", "Longest duration in milliseconds.", false, M.Number()))
                .WithParameter(Query("fromUtc", "Earliest time (UTC, ISO 8601), inclusive.", false))
                .WithParameter(Query("toUtc", "Latest time (UTC, ISO 8601), exclusive.", false));
        }

        private static OpenApiRouteMetadata WithAuditFilters(OpenApiRouteMetadata m)
        {
            return m
                .WithParameter(Query("eventType", "An event type, or a prefix ending in '.' such as auth.", false))
                .WithParameter(Query("result", "success, failure, or denied.", false))
                .WithParameter(Query("sourceIp", "The exact source address.", false))
                .WithParameter(Query("requestId", "The exact request id.", false))
                .WithParameter(Query("isRelayed", "true for Mux Cloud relayed calls, false for local ones.", false, M.Boolean()))
                .WithParameter(Query("fromUtc", "Earliest time (UTC, ISO 8601), inclusive.", false))
                .WithParameter(Query("toUtc", "Latest time (UTC, ISO 8601), exclusive.", false));
        }

        #endregion
    }
}
