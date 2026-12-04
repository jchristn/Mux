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
            "Connects to an unsaved definition (`server`; a blank `authSecret` reuses the secret saved under the same name), runs the MCP handshake, and lists its tools. Always returns 200 with `Connected`; on failure `Error` is a one-line cause (for example `connection refused`, `host not found`, `HTTP 401 Unauthorized`, or `command 'x' was not found on PATH`) and `Details` holds the diagnosis: the request URL, HTTP status, content type, `WWW-Authenticate`, the start of the response body, the MCP client's error, or a stdio server's resolved command and stderr. Auth secrets are never returned.",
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
    }
}
