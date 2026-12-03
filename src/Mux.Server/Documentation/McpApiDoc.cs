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
        /// <summary>Metadata for <c>GET /v3.0/api/mcp-servers</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Mcp,
            "List MCP servers",
            "Returns the configured Model Context Protocol servers. Auth secrets are masked (`AuthSecretSet` reports whether one is stored).",
            operationId: "listMcpServers"))
            .WithResponse(200, OkList("McpServerDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/mcp-servers</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Put = m => Sec(Init(m, ApiDocTags.Mcp,
            "Replace MCP servers",
            "Replaces the MCP server set with the supplied list. `Transport` is `stdio` (uses `Command`/`Args`/`Env`) or `http` (uses `Url`/`McpPath`). A blank `AuthSecret` preserves the stored secret.",
            operationId: "putMcpServers"))
            .WithRequestBody(BodyList("McpServerDto", "The complete desired MCP server set."))
            .WithResponse(200, OkList("McpServerDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/mcp-servers</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Mcp,
            "Delete an MCP server",
            "Deletes the MCP server named by the `name` query parameter.",
            operationId: "deleteMcpServer"))
            .WithParameter(Query("name", "The MCP server name to delete.", true))
            .WithResponse(200, OkList("McpServerDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/mcp-servers/validate</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Validate = m => Sec(Init(m, ApiDocTags.Mcp,
            "Validate an MCP server",
            "Connects to a saved MCP server (`Name`) or an unsaved definition (`Server`; a blank `AuthSecret` reuses the saved server's secret), runs the MCP handshake, and lists its tools. Always returns 200 with `Connected`; on failure `Error` is a one-line cause (for example `connection refused`, `host not found`, `HTTP 401 Unauthorized`, or `command 'x' was not found on PATH`) and `Details` holds the diagnosis: the request URL, HTTP status, content type, `WWW-Authenticate`, the start of the response body, the MCP client's error, or a stdio server's resolved command and stderr. Auth secrets are never returned.",
            operationId: "validateMcpServer"))
            .WithRequestBody(Body("McpValidateRequestDto", "A saved server name or an unsaved server definition."))
            .WithResponse(200, Ok("McpValidateResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
