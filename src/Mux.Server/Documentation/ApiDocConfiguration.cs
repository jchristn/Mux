namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver;
    using WatsonWebserver.Core.OpenApi;

    /// <summary>
    /// Builds the OpenAPI 3.0 document settings for mux's local REST API: the document info, tag groups, the bearer
    /// security scheme, and the reusable component schemas, then publishes <c>/openapi.json</c> and <c>/swagger</c>.
    /// The document and Swagger UI routes are registered in Watson's <c>PreAuthentication</c> group by Watson's
    /// <c>UseOpenApi</c> extension and carry no per-handler auth check, so they are reachable without an API key,
    /// the usual expectation for machine-readable API docs. Every documented operation still advertises the bearer
    /// requirement so generated clients send the key.
    /// </summary>
    public static class ApiDocConfiguration
    {
        /// <summary>
        /// Registers the OpenAPI document (<c>/openapi.json</c>) and Swagger UI (<c>/swagger</c>) on the
        /// webserver, fully configured with the API info, tag groups, bearer security scheme, and the reusable
        /// component schemas. Both routes are unauthenticated.
        /// </summary>
        /// <param name="app">The Watson webserver.</param>
        /// <param name="version">The product version, surfaced as the API document version.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="app"/> is null.</exception>
        public static void Configure(Webserver app, string version)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));

            OpenApiSettings settings = new OpenApiSettings
            {
                DocumentPath = "/openapi.json",
                SwaggerUiPath = "/swagger",
                EnableSwaggerUi = true,
                Info = new OpenApiInfo
                {
                    Title = "mux Local API",
                    Version = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version,
                    Description =
                        "The optional local REST + Server-Sent-Events API exposed by `mux serve`. It binds to " +
                        "loopback by default and lets the desktop app, web dashboard, VS Code extension, and " +
                        "automation manage endpoints, sessions, prompts, subagents, MCP servers, skills, " +
                        "settings, and run chats against any configured (OpenAI-compatible or native) model.\n\n" +
                        "**Authentication.** Send the API key as a bearer token: `Authorization: Bearer <key>`, or " +
                        "use the session cookie from `POST /v3.0/api/session`. A server started without a " +
                        "configured key generates one for the life of the process; there is no unauthenticated " +
                        "mode. This documentation and the Swagger UI are always reachable without a key.\n\n" +
                        "**Conventions.** JSON property names are camelCase; request bodies also bind PascalCase. " +
                        "Properties whose value is null are omitted. Collections are returned as one page: " +
                        "`{ \"items\": [...], \"pageNumber\": 1, \"pageSize\": 25, \"totalCount\": n, " +
                        "\"totalPages\": p }`. Errors are one `ErrorResponse`: `{ \"code\", \"message\", " +
                        "\"requestId\", ... }`. Secrets are never returned: a `*Set` boolean reports whether one is " +
                        "stored, the value field is write-only, and sending it blank preserves the stored value. " +
                        "Reference: docs/REST_API.md.",
                    Contact = new OpenApiContact
                    {
                        Name = "mux",
                        Url = "https://usemux.ai"
                    },
                    License = new OpenApiLicense
                    {
                        Name = "MIT",
                        Url = "https://github.com/jchristn/Mux/blob/main/LICENSE.md"
                    }
                },
                ExternalDocs = new OpenApiExternalDocs
                {
                    Description = "mux documentation and source",
                    Url = "https://github.com/jchristn/Mux"
                },
                IncludePreAuthRoutes = true,
                IncludePostAuthRoutes = true,
                IncludeContentRoutes = false
            };

            settings.SecuritySchemes["bearerAuth"] = new OpenApiSecurityScheme
            {
                Type = "http",
                Scheme = "bearer",
                BearerFormat = "opaque",
                Description = "The local API key, sent as `Authorization: Bearer <key>`."
            };

            // Advertise the bearer requirement globally so generated clients attach the key to every call.
            settings.Security.Add(new Dictionary<string, List<string>> { ["bearerAuth"] = new List<string>() });

            settings.Tags = new List<OpenApiTag>
            {
                new OpenApiTag { Name = ApiDocTags.Health, Description = "Liveness, version, and API contract negotiation." },
                new OpenApiTag { Name = ApiDocTags.Authentication, Description = "Sign the dashboard in, mint one-time bootstrap codes, and issue WebSocket tickets." },
                new OpenApiTag { Name = ApiDocTags.Overview, Description = "A single aggregate of counts, environment facts, and recent sessions for a home screen." },
                new OpenApiTag { Name = ApiDocTags.Endpoints, Description = "Create, read, update, and delete the model endpoints mux can run against." },
                new OpenApiTag { Name = ApiDocTags.Chat, Description = "Run streaming or non-streaming completions, warm a model, and answer tool-approval prompts." },
                new OpenApiTag { Name = ApiDocTags.Sessions, Description = "List, read, upsert, export, and delete saved conversations shared across every mux surface." },
                new OpenApiTag { Name = ApiDocTags.Checkpoints, Description = "Undo or redo the file changes a chat turn made in a git working directory." },
                new OpenApiTag { Name = ApiDocTags.Prompts, Description = "Manage prompt profiles and which one is active." },
                new OpenApiTag { Name = ApiDocTags.Subagents, Description = "Manage subagent definitions used for isolated child runs." },
                new OpenApiTag { Name = ApiDocTags.Plugins, Description = "Manage lifecycle event hooks and custom slash commands." },
                new OpenApiTag { Name = ApiDocTags.Keybindings, Description = "Read and set keybinding overrides." },
                new OpenApiTag { Name = ApiDocTags.Mcp, Description = "Manage Model Context Protocol servers (stdio and HTTP)." },
                new OpenApiTag { Name = ApiDocTags.Skills, Description = "Discover, enable/disable, create, edit, and delete skills." },
                new OpenApiTag { Name = ApiDocTags.Settings, Description = "Read and update the editable server settings (secrets masked)." },
                new OpenApiTag { Name = ApiDocTags.Palettes, Description = "List, choose, create, and delete the color palettes every mux surface shares." },
                new OpenApiTag { Name = ApiDocTags.Usage, Description = "Query usage telemetry (summary, time series, breakdowns, events) and manage pricing." },
                new OpenApiTag { Name = ApiDocTags.Runs, Description = "List active and recently-finished runs, inspect a run's state and task plan, and cancel a run." },
                new OpenApiTag { Name = ApiDocTags.Context, Description = "Build a model-context block (map, summary, or truncation) from a large file." },
                new OpenApiTag { Name = ApiDocTags.Memory, Description = "List, save, and delete the persistent memories the agent reads at the start of every turn." },
                new OpenApiTag { Name = ApiDocTags.Worktrees, Description = "List, prune, and remove the isolated git worktrees mux keeps for subagents and jobs." },
                new OpenApiTag { Name = AdministrationApiDoc.RequestHistoryTag, Description = "List, read, summarize, and delete the calls this server recorded (credentials redacted)." },
                new OpenApiTag { Name = AdministrationApiDoc.AuditTag, Description = "List, read, and delete the security-relevant events this server recorded." }
            };

            CommonSchemas.Register(settings.Schemas);
            HealthSchemas.Register(settings.Schemas);
            OverviewSchemas.Register(settings.Schemas);
            EndpointsSchemas.Register(settings.Schemas);
            ChatSchemas.Register(settings.Schemas);
            SessionsSchemas.Register(settings.Schemas);
            CheckpointsSchemas.Register(settings.Schemas);
            PromptsSchemas.Register(settings.Schemas);
            ContextSchemas.Register(settings.Schemas);
            MemorySchemas.Register(settings.Schemas);
            WorktreesSchemas.Register(settings.Schemas);
            SubagentsSchemas.Register(settings.Schemas);
            PluginsSchemas.Register(settings.Schemas);
            KeybindingsSchemas.Register(settings.Schemas);
            McpSchemas.Register(settings.Schemas);
            McpImportSchemas.Register(settings.Schemas);
            SkillsSchemas.Register(settings.Schemas);
            SettingsSchemas.Register(settings.Schemas);
            UsageSchemas.Register(settings.Schemas);
            PricingSchemas.Register(settings.Schemas);
            RunsSchemas.Register(settings.Schemas);
            PalettesSchemas.Register(settings.Schemas);
            AdministrationSchemas.Register(settings.Schemas);

            OpenApiDocumentWriter.Register(app, settings);
        }
    }
}
