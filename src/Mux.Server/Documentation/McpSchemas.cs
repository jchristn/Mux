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
                ["Name"] = PstrNullable("The name of a saved MCP server."),
                ["Server"] = Ref("McpServerDto"),
                ["TimeoutSeconds"] = Pint("How long to wait, 1 to 120 seconds (default 30).", "int32")
            }, new Dictionary<string, object?> { ["Name"] = "docs", ["Server"] = null, ["TimeoutSeconds"] = 30 });

            s["McpValidateResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("The server name."),
                ["Connected"] = Pbool("Whether the connection and MCP handshake succeeded."),
                ["Method"] = Pstr("The transport: `stdio` or `http`."),
                ["ToolCount"] = Pint("The number of tools discovered.", "int32"),
                ["Tools"] = Parr(Pstr("A tool name, prefixed with the server name."), "The discovered tool names."),
                ["Error"] = PstrNullable("The one-line failure cause, or null on success."),
                ["Details"] = PstrNullable("The diagnostic lines behind Error (URL, HTTP status, headers, response body, client error, stderr), or null."),
                ["ElapsedMs"] = Pint("How long the attempt took, in milliseconds.", "int64")
            }, new Dictionary<string, object?> { ["Name"] = "docs", ["Connected"] = false, ["Method"] = "http", ["ToolCount"] = 0, ["Tools"] = new string[0], ["Error"] = "Failed to connect to HTTP MCP server 'docs' at http://127.0.0.1:8080: HTTP 401 Unauthorized", ["Details"] = "Request: POST http://127.0.0.1:8080/mcp (JSON-RPC initialize)\nResponse: HTTP 401 Unauthorized in 4 ms\nBody: {\"error\":\"invalid token\"}", ["ElapsedMs"] = 41 });

            s["McpServerDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Unique server name."),
                ["Transport"] = Pstr("Transport: `stdio` or `http`."),
                ["Command"] = PstrNullable("Executable for stdio servers."),
                ["Args"] = Parr(Pstr("An argument."), "Args for stdio servers."),
                ["Env"] = Parr(Pstr("A KEY=VALUE entry."), "Environment entries for stdio servers."),
                ["Url"] = PstrNullable("Base URL for http servers."),
                ["McpPath"] = PstrNullable("Streamable HTTP MCP path."),
                ["AuthType"] = Pstr("Auth type: `none`, `bearer`, or `apikey`."),
                ["AuthHeader"] = PstrNullable("Header name for apikey auth."),
                ["AuthSecretSet"] = Pbool("Whether an auth secret is stored (read-only)."),
                ["AuthSecret"] = PstrNullable("New auth secret; blank/null preserves the stored secret. Never returned on read.")
            }, new Dictionary<string, object?>
            {
                ["Name"] = "filesystem", ["Transport"] = "stdio", ["Command"] = "npx",
                ["Args"] = new object[] { "-y", "@modelcontextprotocol/server-filesystem", "C:/Code" },
                ["Env"] = new object[0], ["AuthType"] = "none", ["AuthSecretSet"] = false
            }, description: "An MCP server projected for editing. The auth secret is masked.");
        }
    }
}
