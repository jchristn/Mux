namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>MCP Servers</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class McpApiDoc
    {
        /// <summary>Metadata for the per-record MCP server routes under <c>/v3.0/api/mcp-servers</c>.</summary>
        internal static readonly RecordRouteDocs Records = RecordRouteDocs.For(ApiDocTags.Mcp, "MCP server", "McpServerDto", "McpServer", "name, transport",
            "`transport` is `stdio` (uses `command`, `args`, `env`) or `http` (uses `url`, `mcpPath`). Auth secrets are masked on read (`authSecretSet`); a blank `authSecret` keeps the stored secret.");

        /// <summary>Metadata for <c>POST /v3.0/api/mcp-servers/validate</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Validate = m => Sec(Init(m, ApiDocTags.Mcp,
            "Validate an unsaved MCP server",
            "Connects to an unsaved definition (`server`; a blank `authSecret` reuses the secret saved under the same name), runs the MCP handshake, and lists its tools. Always returns 200 with `connected`; on failure `error` is a one-line cause (for example `connection refused`, `host not found`, `HTTP 401 Unauthorized`, or `command 'x' was not found on PATH`) and `details` holds the diagnosis: the request URL, HTTP status, content type, `WWW-Authenticate`, the start of the response body, the MCP client's error, or a stdio server's resolved command and stderr. Auth secrets are never returned.",
            operationId: "validateMcpServer"))
            .WithRequestBody(Body("McpValidateRequestDto", "The unsaved server definition and an optional timeout."))
            .WithResponse(200, Ok("McpValidateResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/mcp-servers/{id}/validate</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ValidateSaved = m => Sec(Init(m, ApiDocTags.Mcp,
            "Validate a saved MCP server",
            "Connects to a saved MCP server, runs the MCP handshake, and lists its tools. Answers like the unsaved form: 200 with `connected`, and on failure a one-line `error` with diagnostic `details`.",
            operationId: "validateSavedMcpServer"))
            .WithParameter(PathParam("id", "The MCP server id; a name is accepted too."))
            .WithRequestBody(OptionalBody("McpValidateRequestDto", "Optional `timeoutSeconds` (1 to 120, default 30)."))
            .WithResponse(200, Ok("McpValidateResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/mcp/import/candidates</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> ImportCandidates = m => Sec(Init(m, ApiDocTags.Mcp,
            "List MCP servers to import from other tools",
            "Reads the MCP configuration of Claude Desktop, Claude Code (`~/.claude.json`, `.mcp.json`), Cursor, VS Code (stable and Insiders, JSONC), Codex (`config.toml`), and Gemini CLI on this machine and lists every server they define. Changes nothing. `sources` has one report per file mux knows of (`exists`, `error`, `serverCount`, `importableCount`, and the remembered `decision`). Each candidate has a `status`: `new`, or skipped as `duplicate` (same name, same command and arguments, or same URL as a server mux has, or an earlier source in the scan), `unsupported` (for example the legacy SSE transport), `disabled`, or `invalid`, with a stable `reasonCode`. Literal secrets are never returned: `secrets` names each one and `server` carries the environment reference mux would store instead. Project files are listed only when `projectDirectory` is given.",
            operationId: "listMcpImportCandidates"))
            .WithParameter(Query("projectDirectory", "An absolute project directory whose checked-in files (`.mcp.json`, `.cursor/mcp.json`, `.vscode/mcp.json`, `.gemini/settings.json`) to include.", false))
            .WithResponse(200, Ok("McpImportCandidatesResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/mcp/import</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Import = m => Sec(Init(m, ApiDocTags.Mcp,
            "Import MCP servers from other tools",
            "Imports the new servers of the named `sources` (source keys such as `cursor:user` or `claude-code:project`, or bare ids, which mean the user scope) or only the listed `candidates`, into `mcp-servers.json`. Servers are saved with environment references in place of literal secrets unless their id is in `includeSecrets`. Sources in `decline` are remembered as declined, and imported files as accepted, in `mcp-import.json` (unless `remember` is false), so clients never ask twice. `dryRun` saves and remembers nothing. A project file is imported only when named explicitly.",
            operationId: "importMcpServers"))
            .WithRequestBody(Body("McpImportRequestDto", "The sources or servers to import, the secrets to copy, and the sources declined."))
            .WithResponse(200, Ok("McpImportResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());
    }
}
