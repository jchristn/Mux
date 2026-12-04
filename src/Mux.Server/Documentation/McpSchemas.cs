namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>MCP Servers</c> operations.
    /// </summary>
    internal static class McpSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["McpValidateRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["name"] = PstrNullable("The name of a saved MCP server."),
                ["server"] = Ref("McpServerDto"),
                ["timeoutSeconds"] = PintNullable("How long to wait, 1 to 120 seconds (default 30).", "int32")
            }, new Dictionary<string, object?> { ["name"] = "docs", ["server"] = null, ["timeoutSeconds"] = 30 });

            s["McpValidateResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["name"] = Pstr("The server name."),
                ["connected"] = Pbool("Whether the connection and MCP handshake succeeded."),
                ["method"] = Pstr("The transport: `stdio` or `http`."),
                ["toolCount"] = Pint("The number of tools discovered.", "int32"),
                ["tools"] = Parr(Pstr("A tool name, prefixed with the server name."), "The discovered tool names."),
                ["error"] = PstrNullable("The one-line failure cause, or null on success."),
                ["details"] = PstrNullable("The diagnostic lines behind Error (URL, HTTP status, headers, response body, client error, stderr), or null."),
                ["elapsedMs"] = Pint("How long the attempt took, in milliseconds.", "int64")
            }, new Dictionary<string, object?> { ["name"] = "docs", ["connected"] = false, ["method"] = "http", ["toolCount"] = 0, ["tools"] = new string[0], ["error"] = "Failed to connect to HTTP MCP server 'docs' at http://127.0.0.1:8080: HTTP 401 Unauthorized", ["details"] = "Request: POST http://127.0.0.1:8080/mcp (JSON-RPC initialize)\nResponse: HTTP 401 Unauthorized in 4 ms\nBody: {\"error\":\"invalid token\"}", ["elapsedMs"] = 41 });

            s["McpServerDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("The stable record id (prefixed PrettyId); null on a create body."),
                ["revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["name"] = Pstr("Unique server name."),
                ["transport"] = Pstr("Transport: `stdio` or `http`."),
                ["command"] = PstrNullable("Executable for stdio servers."),
                ["args"] = Parr(Pstr("An argument."), "Args for stdio servers."),
                ["env"] = Parr(Pstr("A KEY=VALUE entry."), "Environment entries for stdio servers."),
                ["url"] = PstrNullable("Base URL for http servers."),
                ["mcpPath"] = PstrNullable("Streamable HTTP MCP path."),
                ["authType"] = Pstr("Auth type: `none`, `bearer`, or `apikey`."),
                ["authHeader"] = PstrNullable("Header name for apikey auth."),
                ["authSecretSet"] = Pbool("Whether an auth secret is stored (read-only)."),
                ["authSecret"] = PstrNullable("New auth secret; blank/null preserves the stored secret. Never returned on read.")
            }, new Dictionary<string, object?>
            {
                ["name"] = "filesystem", ["transport"] = "stdio", ["command"] = "npx",
                ["args"] = new object[] { "-y", "@modelcontextprotocol/server-filesystem", "C:/Code" },
                ["env"] = new object[0], ["authType"] = "none", ["authSecretSet"] = false
            }, description: "An MCP server projected for editing. The auth secret is masked.");
        }
    }
}
