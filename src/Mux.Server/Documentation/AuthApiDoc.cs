namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI metadata for the sign-in routes registered by <see cref="Routes.AuthRoutes"/>: the dashboard session,
    /// bootstrap codes, and WebSocket tickets. The schemas are inline.
    /// </summary>
    public static class AuthApiDoc
    {
        #region Public-Members

        /// <summary>Metadata for <c>POST /v3.0/api/session</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SessionCreate = m => Init(m,
            "Sign the dashboard in",
            "Exchanges exactly one of a single-use `bootstrapCode` (60 seconds, from the dashboard URL fragment) or the typed `apiKey` for the dashboard session cookie (`HttpOnly`, `SameSite=Strict`, 24 hours, lost on server restart). Refused with 403 when the request's `Origin` is another site, and with 429 and `Retry-After` after 10 failed attempts from one address within 60 seconds.",
            "createAuthSession")
            .WithRequestBody(new OpenApiRequestBodyMetadata
            {
                Description = "Exactly one of the two fields.",
                Required = true,
                Content = new Dictionary<string, OpenApiMediaTypeMetadata>
                {
                    ["application/json"] = new OpenApiMediaTypeMetadata { Schema = Obj(new Dictionary<string, M> { ["bootstrapCode"] = Str("A bootstrap code."), ["apiKey"] = Str("The server's API key.") }) }
                }
            })
            .WithResponse(200, OpenApiResponseMetadata.Json("Signed in; the response sets the session cookie.", SessionSchema()))
            .WithResponse(400, Error("Neither or both fields were sent."))
            .WithResponse(401, Error("The code or key was not accepted."))
            .WithResponse(403, Error("The request came from another site's page."))
            .WithResponse(429, Error("Too many failed attempts from this address; see `Retry-After`."));

        /// <summary>Metadata for <c>GET /v3.0/api/session</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SessionGet = m => Sec(Init(m,
            "Read the caller's authentication",
            "Returns 200 with the scheme (`bearer`, `session`, or `ticket`) when the caller is authenticated, else 401. The dashboard calls it at load to decide whether to show its sign-in screen.",
            "getAuthSession"))
            .WithResponse(200, OpenApiResponseMetadata.Json("Authenticated.", SessionSchema()))
            .WithResponse(401, Error("Not authenticated."));

        /// <summary>Metadata for <c>DELETE /v3.0/api/session</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SessionDelete = m => Init(m,
            "Sign the dashboard out",
            "Revokes the session named by the cookie, if any, and clears the cookie.",
            "deleteAuthSession")
            .WithResponse(200, OpenApiResponseMetadata.Json("Signed out.", SessionSchema()));

        /// <summary>Metadata for <c>POST /v3.0/api/bootstrap-codes</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> BootstrapCodeCreate = m => Sec(Init(m,
            "Issue a dashboard bootstrap code",
            "Issues a single-use code, valid 60 seconds, that signs a browser in to the dashboard. Open `dashboardPath` (`/dashboard#code=...`) on this server; the page removes the code from the address bar and exchanges it at `POST /v3.0/api/session`.",
            "createBootstrapCode"))
            .WithResponse(201, OpenApiResponseMetadata.Json("Issued.", Obj(new Dictionary<string, M> { ["code"] = Str("The code."), ["expiresUtc"] = Str("Expiry, UTC.", "date-time"), ["dashboardPath"] = Str("Path to open, with the code in the fragment.") })))
            .WithResponse(401, Error("Not authenticated."));

        /// <summary>Metadata for <c>POST /v3.0/api/ws-tickets</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> WebSocketTicketCreate = m => Sec(Init(m,
            "Issue a WebSocket ticket",
            "Issues a single-use ticket, valid 30 seconds, for one `/v3.0/ws?ticket=...` upgrade. Browsers use it because they cannot set `Authorization` on a WebSocket; native clients send the bearer header instead. The API key is never accepted in a WebSocket URL.",
            "createWebSocketTicket"))
            .WithResponse(201, OpenApiResponseMetadata.Json("Issued.", Obj(new Dictionary<string, M> { ["ticket"] = Str("The ticket."), ["expiresUtc"] = Str("Expiry, UTC.", "date-time") })))
            .WithResponse(401, Error("Not authenticated."));

        /// <summary>Metadata for <c>GET /v3.0/api/auth/context</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ContextGet = m => Sec(Init(m,
            "Read the caller's principal and remote policy",
            "Returns who the caller is (`localKey` or `cloudRelay`), the scheme, whether the request was relayed by Mux Cloud, and whether this caller may answer tool approvals (`cloud.allowRemoteToolApproval` for relayed callers). Dashboards use it to gate UI; the server enforces the same rules.",
            "getAuthContext"))
            .WithResponse(200, OpenApiResponseMetadata.Json("The caller's context.", M.CreateRef("AuthContextDto")))
            .WithResponse(401, Error("Not authenticated."));

        #endregion

        #region Private-Methods

        private static OpenApiRouteMetadata Init(OpenApiRouteMetadata m, string summary, string description, string operationId)
        {
            m.Summary = summary;
            m.Description = description;
            m.OperationId = operationId;
            m.WithTag(ApiDocTags.Authentication);
            return m;
        }

        private static OpenApiRouteMetadata Sec(OpenApiRouteMetadata m)
        {
            m.Security = new List<string> { "bearerAuth" };
            return m;
        }

        private static OpenApiResponseMetadata Error(string description) => OpenApiResponseMetadata.Json(description, M.CreateRef("ErrorResponse"));

        private static M SessionSchema() => Obj(new Dictionary<string, M>
        {
            ["authenticated"] = new M { Type = "boolean", Description = "Whether the caller is authenticated." },
            ["scheme"] = Str("`bearer`, `session`, `ticket`, or `none`."),
            ["expiresUtc"] = new M { Type = "string", Format = "date-time", Description = "Expiry of a session created by this call, UTC.", Nullable = true }
        });

        private static M Obj(Dictionary<string, M> properties) => new M { Type = "object", Properties = properties };

        private static M Str(string description) => new M { Type = "string", Description = description };

        private static M Str(string description, string format) => new M { Type = "string", Format = format, Description = description };

        #endregion
    }
}
