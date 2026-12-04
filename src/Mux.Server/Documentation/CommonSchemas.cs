namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas shared across tags: the error body, its field errors, and the
    /// caller's auth context.
    /// </summary>
    internal static class CommonSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["FieldError"] = Obj(new Dictionary<string, M>
            {
                ["field"] = Pstr("The field, in its JSON or query-string spelling."),
                ["code"] = Pstr("Stable detail code, for example `Required` or `Invalid`."),
                ["message"] = Pstr("English message."),
                ["args"] = new M { Type = "object", Description = "Interpolation values for the localized text, or null.", Nullable = true }
            }, null, new List<string> { "field", "code", "message" }, "One field problem.");

            s["AuthContextDto"] = Obj(new Dictionary<string, M>
            {
                ["principal"] = Pstr("`localKey` or `cloudRelay`."),
                ["scheme"] = Pstr("`bearer`, `session`, or `ticket`."),
                ["relayed"] = Pbool("Whether the request came through the Mux Cloud relay."),
                ["relayBasePath"] = PstrNullable("The relay base path, for example `/m/mch_abc`."),
                ["toolApprovalAllowed"] = Pbool("Whether this caller may answer tool approvals."),
                ["requestId"] = Pstr("The request id.")
            }, new Dictionary<string, object?> { ["principal"] = "localKey", ["scheme"] = "bearer", ["relayed"] = false, ["toolApprovalAllowed"] = true }, null, "The caller's principal and remote policy.");

            s["ErrorResponse"] = Obj(new Dictionary<string, M>
            {
                ["code"] = Pstr("Stable PascalCase error code: BadRequest, ValidationFailed, InvalidHost, Unauthorized, Forbidden, OriginNotAllowed, NotFound, Conflict, ProtectedRecord, PreconditionFailed, BodyTooLarge, ClientUpgradeRequired, TooManyAttempts, InternalServerError, UpstreamError, Unavailable."),
                ["message"] = Pstr("English message, shown when the client has no translation."),
                ["requestId"] = Pstr("The request id, also sent as the `X-Request-Id` header."),
                ["errors"] = new M { Type = "array", Items = Ref("FieldError"), Description = "Per-field problems, when the request failed validation.", Nullable = true },
                ["field"] = PstrNullable("The field the error is about."),
                ["detailCode"] = PstrNullable("Finer-grained stable code under `code`."),
                ["args"] = new M { Type = "object", Description = "Interpolation values for the localized message, or null.", Nullable = true },
                ["retryAfterSeconds"] = PintNullable("Seconds before retrying (429); matches `Retry-After`."),
                ["reason"] = PstrNullable("Denials (403): short machine-readable reason."),
                ["requiredPermission"] = PstrNullable("Denials (403): the permission or setting the request needed."),
                ["requestType"] = PstrNullable("Denials (403): the route's operation class."),
                ["resourceId"] = PstrNullable("Denials (403): the resource the request addressed.")
            }, new Dictionary<string, object?> { ["code"] = "NotFound", ["message"] = "No endpoint has the id or name 'ep_x'.", ["requestId"] = "req_0f3c" },
               new List<string> { "code", "message" }, "The error body every failed call returns (the same shape as Mux Cloud).");
        }
    }
}
