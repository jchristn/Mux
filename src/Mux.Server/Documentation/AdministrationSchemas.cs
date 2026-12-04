namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the component schemas of the administration operations (request history, audit, settings
    /// administration, restart) and the <c>/v3.0</c> error body they share.
    /// </summary>
    internal static class AdministrationSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["FieldError"] = Obj(new Dictionary<string, M>
            {
                ["field"] = Pstr("The field or parameter, for example rest.port."),
                ["code"] = Pstr("Stable code, for example OutOfRange."),
                ["message"] = Pstr("English message.")
            }, new Dictionary<string, object?> { ["field"] = "rest.port", ["code"] = "OutOfRange", ["message"] = "rest.port must be between 1 and 65535." });

            s["ErrorResponse"] = Obj(new Dictionary<string, M>
            {
                ["code"] = Pstr("Stable PascalCase code, for example NotFound, ValidationFailed, Unauthorized."),
                ["message"] = Pstr("English message."),
                ["requestId"] = PstrNullable("The request id, also in the X-Request-Id header."),
                ["errors"] = new M { Type = "array", Items = Ref("FieldError"), Description = "Per-field errors, when any.", Nullable = true },
                ["field"] = PstrNullable("The field the error is about, when there is one."),
                ["detailCode"] = PstrNullable("A finer-grained stable code."),
                ["args"] = new M { Type = "object", Description = "Interpolation values for the localized message.", Nullable = true },
                ["retryAfterSeconds"] = PintNullable("Seconds before retrying (429).")
            }, new Dictionary<string, object?> { ["code"] = "NotFound", ["message"] = "No audit record has id 'aud_x'.", ["requestId"] = "req_9f2c4b7a1d3e5f60", ["field"] = "id" });

            s["DeletedCountResponse"] = Obj(new Dictionary<string, M>
            {
                ["deletedCount"] = Pint("Records deleted.")
            }, new Dictionary<string, object?> { ["deletedCount"] = 12 });

            s["RequestHistoryEntry"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Entry id (rqh_...)."),
                ["requestId"] = Pstr("The request's X-Request-Id."),
                ["method"] = Pstr("HTTP method."),
                ["path"] = Pstr("Path without the query string."),
                ["query"] = Pstr("Query string with credential parameters redacted."),
                ["statusCode"] = Pint("Response status."),
                ["durationMs"] = Pnum("Server time in milliseconds."),
                ["requestBytes"] = Pint("Request body length.", "int64"),
                ["responseBytes"] = Pint("Response body length (0 when streamed).", "int64"),
                ["sourceIp"] = Pstr("TCP peer address."),
                ["userAgent"] = Pstr("User-Agent header."),
                ["authScheme"] = Pstr("bearer, session, ticket, or none."),
                ["isRelayed"] = Pbool("Whether the call came through Mux Cloud."),
                ["requestHeaders"] = new M { Type = "object", Description = "Request headers, credentials redacted. Omitted in lists.", Nullable = true },
                ["responseHeaders"] = new M { Type = "object", Description = "Response headers, credentials redacted. Omitted in lists.", Nullable = true },
                ["requestBody"] = PstrNullable("Request body, truncated. Omitted in lists."),
                ["responseBody"] = PstrNullable("Response body, truncated. Omitted in lists."),
                ["requestBodyTruncated"] = Pbool("Whether the stored request body was cut short."),
                ["responseBodyTruncated"] = Pbool("Whether the stored response body was cut short."),
                ["bodiesExcluded"] = Pbool("Whether the route's bodies are never stored (secrets or conversation content)."),
                ["createdUtc"] = Pstr("When the request finished (UTC).", "date-time")
            }, new Dictionary<string, object?> { ["id"] = "rqh_01JD3M5ZK7T2R8W4Q6Y9P3N1A0", ["requestId"] = "req_9f2c4b7a1d3e5f60", ["method"] = "GET", ["path"] = "/v3.0/api/endpoints", ["query"] = "", ["statusCode"] = 200, ["durationMs"] = 3.2, ["requestBytes"] = 0, ["responseBytes"] = 812, ["sourceIp"] = "127.0.0.1", ["userAgent"] = "mux-vscode/3.0.0", ["authScheme"] = "bearer", ["isRelayed"] = false, ["requestBodyTruncated"] = false, ["responseBodyTruncated"] = false, ["bodiesExcluded"] = false, ["createdUtc"] = "2026-12-03T17:00:00.000Z" });

            s["RequestHistoryBucket"] = Obj(new Dictionary<string, M>
            {
                ["bucketStartUtc"] = Pstr("Bucket start (UTC, inclusive).", "date-time"),
                ["bucketEndUtc"] = Pstr("Bucket end (UTC, exclusive).", "date-time"),
                ["successCount"] = Pint("Statuses below 400.", "int64"),
                ["failureCount"] = Pint("Statuses of 400 and above.", "int64"),
                ["averageDurationMs"] = Pnum("Mean duration; 0 when empty.")
            });

            s["RequestHistorySummary"] = Obj(new Dictionary<string, M>
            {
                ["fromUtc"] = Pstr("Range start (UTC).", "date-time"),
                ["toUtc"] = Pstr("Range end (UTC).", "date-time"),
                ["bucketMinutes"] = Pint("Bucket width in minutes."),
                ["totalCount"] = Pint("Requests in the range.", "int64"),
                ["totalSuccess"] = Pint("Statuses below 400.", "int64"),
                ["totalFailure"] = Pint("Statuses of 400 and above.", "int64"),
                ["averageDurationMs"] = Pnum("Mean duration over the range."),
                ["buckets"] = Parr(Ref("RequestHistoryBucket"), "Every bucket of the range, empty ones included.")
            });

            s["AuditRecord"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Record id (aud_...)."),
                ["eventType"] = Pstr("auth.sign_in, auth.sign_out, auth.failure, auth.rate_limited, auth.websocket_denied, access.denied, auth.key_changed, settings.update, server.restart, cloud.sign_in, cloud.sign_out, sync.enable, sync.disable, sync.unlock, sync.reset, endpoints.export_unmasked, or audit.delete."),
                ["result"] = Pstr("success, failure, or denied."),
                ["reason"] = Pstr("Stable reason for failures and denials, for example invalid_credential."),
                ["requestId"] = Pstr("The request id, or empty."),
                ["traceId"] = Pstr("W3C trace id, or empty."),
                ["principal"] = Pstr("local-user or anonymous."),
                ["authScheme"] = Pstr("bearer, session, ticket, or none."),
                ["isRelayed"] = Pbool("Whether the request came through Mux Cloud."),
                ["method"] = Pstr("HTTP method, or empty."),
                ["path"] = Pstr("Path, or empty."),
                ["sourceIp"] = Pstr("TCP peer address, or empty."),
                ["statusCode"] = Pint("Response status, or 0."),
                ["resource"] = Pstr("What the event is about, or empty."),
                ["detail"] = Pstr("Non-secret detail such as the changed setting paths, or empty."),
                ["createdUtc"] = Pstr("When it happened (UTC).", "date-time")
            }, new Dictionary<string, object?> { ["id"] = "aud_01JD3M5ZK7T2R8W4Q6Y9P3N1A0", ["eventType"] = "settings.update", ["result"] = "success", ["reason"] = "", ["requestId"] = "req_9f2c4b7a1d3e5f60", ["traceId"] = "", ["principal"] = "local-user", ["authScheme"] = "session", ["isRelayed"] = false, ["method"] = "PATCH", ["path"] = "/v3.0/api/settings", ["sourceIp"] = "127.0.0.1", ["statusCode"] = 200, ["resource"] = "settings", ["detail"] = "rest.requestHistory.retentionDays", ["createdUtc"] = "2026-12-03T17:00:00.000Z" });

            s["SettingsFieldInfo"] = Obj(new Dictionary<string, M>
            {
                ["path"] = Pstr("settings.json path, for example rest.port."),
                ["section"] = Pstr("Display section; top-level settings are in general."),
                ["type"] = Pstr("string, integer, number, boolean, enum, or stringList."),
                ["applyMode"] = Pstr("live or restart."),
                ["restartRequired"] = Pbool("Whether a change applies only after a restart."),
                ["pendingRestart"] = Pbool("Whether a saved change waits for a restart."),
                ["secret"] = Pbool("Whether the value is secret (masked)."),
                ["secretSet"] = new M { Type = "boolean", Description = "For a secret, whether one is stored.", Nullable = true },
                ["value"] = new M { Description = "The value in effect; secrets read (set) or (not set)." },
                ["default"] = new M { Description = "The built-in default." },
                ["minimum"] = new M { Type = "number", Description = "Lowest number allowed.", Nullable = true },
                ["maximum"] = new M { Type = "number", Description = "Highest number allowed.", Nullable = true },
                ["allowedValues"] = new M { Type = "array", Items = M.String(), Description = "Allowed values of an enum field.", Nullable = true },
                ["format"] = Pstr("any, notBlank, url, hostname, or key."),
                ["environmentVariable"] = PstrNullable("Overriding environment variable."),
                ["envOverridden"] = Pbool("Whether the environment variable is set (the field is read only)."),
                ["description"] = Pstr("What the setting does.")
            }, new Dictionary<string, object?> { ["path"] = "rest.port", ["section"] = "rest", ["type"] = "integer", ["applyMode"] = "restart", ["restartRequired"] = true, ["pendingRestart"] = false, ["secret"] = false, ["value"] = 8710, ["default"] = 8710, ["minimum"] = 1, ["maximum"] = 65535, ["format"] = "any", ["envOverridden"] = false, ["description"] = "Listener port." });

            s["SettingsFieldsResponse"] = Obj(new Dictionary<string, M>
            {
                ["fields"] = Parr(Ref("SettingsFieldInfo"), "Every administrable setting."),
                ["restartAvailable"] = Pbool("Whether POST /v3.0/api/restart can restart this server."),
                ["pendingRestart"] = Parr(M.String(), "Paths saved since start that wait for a restart.")
            });

            s["SettingsUpdateResponse"] = Obj(new Dictionary<string, M>
            {
                ["changed"] = Parr(M.String(), "Paths that changed."),
                ["restartRequired"] = Parr(M.String(), "Changed paths that apply after a restart."),
                ["fields"] = Parr(Ref("SettingsFieldInfo"), "Every administrable setting after the change."),
                ["restartAvailable"] = Pbool("Whether POST /v3.0/api/restart can restart this server."),
                ["pendingRestart"] = Parr(M.String(), "Paths saved since start that wait for a restart.")
            });

            s["RestartResponse"] = Obj(new Dictionary<string, M>
            {
                ["accepted"] = Pbool("Always true."),
                ["pendingRestart"] = Parr(M.String(), "The saved changes the restart applies.")
            }, new Dictionary<string, object?> { ["accepted"] = true, ["pendingRestart"] = new List<string> { "rest.port" } });
        }
    }
}
