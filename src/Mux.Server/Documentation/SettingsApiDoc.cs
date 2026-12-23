namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Settings</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class SettingsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/search/settings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SearchGet = m => Sec(Init(m, ApiDocTags.Settings,
            "Read web search settings",
            "Whether web search is on, whether providers fall back, the known provider types, and the providers (read-only here; write them through `/search/providers`). API keys are never returned; `apiKeySet` reports whether one is stored.",
            operationId: "getSearchSettings"))
            .WithResponse(200, Ok("SearchSettingsDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/search/settings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SearchPut = m => Sec(Init(m, ApiDocTags.Settings,
            "Change web search switches",
            "Sets `enabled` and `allowFallback`. Providers in the body are ignored; they change only through their own routes.",
            operationId: "putSearchSettings"))
            .WithRequestBody(Body("SearchSettingsDto", "The switches."))
            .WithResponse(200, Ok("SearchSettingsDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for the per-record search provider routes under <c>/v3.0/api/search/providers</c>.</summary>
        internal static readonly RecordRouteDocs SearchProviderRecords = RecordRouteDocs.For(ApiDocTags.Settings, "search provider", "SearchProviderDto", "SearchProvider", "name, providerType",
            "`providerType` is `tavily` or `you`. A blank `apiKey` keeps the stored key.");

        /// <summary>Metadata for <c>POST /v3.0/api/search/providers/{id}/default</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SearchProviderDefault = m => Sec(Init(m, ApiDocTags.Settings,
            "Make a search provider the default",
            "Makes one provider the default and clears the flag on the others.",
            operationId: "setDefaultSearchProvider"))
            .WithParameter(PathParam("id", "The search provider id; a name is accepted too."))
            .WithResponse(200, Ok("SearchProviderDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/cloud/status</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> CloudStatusGet = m => Sec(Init(m, ApiDocTags.Settings,
            "Mux Cloud connection status",
            "Returns this machine's Mux Cloud tunnel status: `state` is one of `Disabled`, `Connecting`, `Connected`, `Reconnecting`, `SignedOut`, or `Revoked`, with the reason, server URL, machine name, account email, and whether remote tool approval is allowed.",
            operationId: "getCloudStatus"))
            .WithResponse(200, Ok("CloudStatus"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/cloud/login</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> CloudLogin = m => Sec(Init(m, ApiDocTags.Settings,
            "Sign this machine in to Mux Cloud",
            "Exchanges a Mux Cloud email and password for a machine credential (saved in settings.json under `cloud`; the password is never stored) and connects the tunnel. Anyone signed in to the account can then use this machine remotely, including approving tools unless `cloud.allowRemoteToolApproval` is false.",
            operationId: "cloudLogin"))
            .WithRequestBody(Body("CloudLoginRequestDto", "The Mux Cloud credentials."))
            .WithResponse(200, Ok("CloudStatus"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/cloud/logout</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> CloudLogout = m => Sec(Init(m, ApiDocTags.Settings,
            "Sign this machine out of Mux Cloud",
            "Deletes the machine credential, turns the connection off, and closes the tunnel.",
            operationId: "cloudLogout"))
            .WithResponse(200, Ok("CloudStatus"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/settings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Settings,
            "Read settings",
            "Returns the editable server settings. The REST API key is masked (`rest.apiKeySet` reports whether one is stored; `rest.apiKey` is never returned).",
            operationId: "getSettings"))
            .WithResponse(200, Ok("SettingsDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/settings</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Settings,
            "Update settings",
            "Updates the server settings. Values are clamped/normalized on write. The REST API key changes only when a non-blank `rest.apiKey` is supplied.",
            operationId: "putSettings"))
            .WithRequestBody(Body("SettingsDto", "The desired settings."))
            .WithResponse(200, Ok("SettingsDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/settings/approval-rules</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ApprovalRulesGet = m => Sec(Init(m, ApiDocTags.Settings,
            "Read approval rules",
            "The user's approval rules (`approvalRules` in settings.json) in order, plus the rules of the project containing `workingDirectory` (`.mux/settings.json`, read-only here). Rules match tool calls by tool name and an optional subject glob and allow, ask, or deny them; the last match wins and a hard deny always wins. Project allow rules apply only when the project is trusted (`applied` is false otherwise).",
            operationId: "getApprovalRules"))
            .WithParameter(Query("workingDirectory", "A directory inside the project whose rules to include. Defaults to the server's current directory.", false, M.String()))
            .WithResponse(200, Ok("ApprovalRulesDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/settings/approval-rules</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ApprovalRulesPut = m => Sec(Init(m, ApiDocTags.Settings,
            "Replace approval rules",
            "Replaces the user's approval rules with `rules`, in order. Every rule is validated first (action `allow`, `ask`, or `deny`; `hard` only on deny; patterns without control characters, at most 2048 characters; at most 500 rules) and nothing is written when any is invalid. Applies to the next tool call of every surface.",
            operationId: "putApprovalRules"))
            .WithRequestBody(Body("ApprovalRulesRequest", "The new rules."))
            .WithResponse(200, Ok("ApprovalRulesDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/settings/routing</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> RoutingGet = m => Sec(Init(m, ApiDocTags.Settings,
            "Read model routing",
            "The routing profiles from routing.json and the active one, the configured endpoint names a rule can route to, the spend caps (`limits` in settings.json), today's recorded spend, and warnings (rules after a catch-all, rules naming endpoints that are not configured, profiles without a catch-all). For each model call the first rule whose `when` conditions all hold picks the endpoint; with no match the run's own endpoint is used.",
            operationId: "getRoutingSettings"))
            .WithResponse(200, Ok("RoutingSettingsDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/settings/routing</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> RoutingPut = m => Sec(Init(m, ApiDocTags.Settings,
            "Replace model routing",
            "Replaces routing.json with `profiles` and `activeProfile` (null turns routing off). Every profile is validated first (unique names; each rule needs an `endpoint`; `mode` is `plan` or `normal`; `callKind` is `main`, `compaction`, `summary`, or `title`; `subagent` is a valid glob; `activeProfile` names a profile) and nothing is written when any is invalid. A rule naming an endpoint that is not configured is allowed (a warning) and falls back to the run's own endpoint. Applies to the next run of every surface.",
            operationId: "putRoutingSettings"))
            .WithRequestBody(Body("RoutingSettingsRequest", "The new routing configuration."))
            .WithResponse(200, Ok("RoutingSettingsDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
