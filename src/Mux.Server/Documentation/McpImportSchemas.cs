namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the component schemas (with example values) of the MCP import operations.
    /// </summary>
    internal static class McpImportSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["McpImportSecret"] = Obj(new Dictionary<string, M>
            {
                ["field"] = Pstr("Where the secret was: `env`, `header`, `arg`, or `url`."),
                ["key"] = Pstr("The environment variable or header name (or `argument N`, `query`, `user info`)."),
                ["reference"] = Pstr("The environment reference stored instead, for example `${GITHUB_TOKEN}`; empty when the value is left out.")
            }, new Dictionary<string, object?> { ["field"] = "env", ["key"] = "GITHUB_TOKEN", ["reference"] = "${GITHUB_TOKEN}" },
            description: "A literal secret found in an imported server. Its value is never returned.");

            s["McpImportSourceReport"] = Obj(new Dictionary<string, M>
            {
                ["source"] = Pstr("The source id: `claude-code`, `claude-desktop`, `cursor`, `vscode`, `codex`, or `gemini`."),
                ["sourceName"] = Pstr("The source's product name."),
                ["scope"] = Pstr("`user` or `project`."),
                ["sourceKey"] = Pstr("`<source>:<scope>`, the selector to import or decline it."),
                ["path"] = Pstr("The absolute path of the file."),
                ["exists"] = Pbool("Whether the file exists."),
                ["error"] = PstrNullable("Why the file could not be read or parsed, or null."),
                ["serverCount"] = Pint("How many servers the file defines.", "int32"),
                ["importableCount"] = Pint("How many of them are new to mux.", "int32"),
                ["decision"] = PstrNullable("The remembered answer, `accepted` or `declined`, or null when never asked."),
                ["decidedUtc"] = PstrNullable("When the answer was given (UTC), or null.", "date-time")
            }, new Dictionary<string, object?> { ["source"] = "cursor", ["sourceName"] = "Cursor", ["scope"] = "user", ["sourceKey"] = "cursor:user", ["path"] = "/home/ada/.cursor/mcp.json", ["exists"] = true, ["error"] = null, ["serverCount"] = 2, ["importableCount"] = 1, ["decision"] = null, ["decidedUtc"] = null },
            description: "What a scan found in one configuration file.");

            s["McpImportCandidateDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("`<source>:<scope>:<name>`."),
                ["source"] = Pstr("The source id."),
                ["sourceName"] = Pstr("The source's product name."),
                ["scope"] = Pstr("`user` or `project`."),
                ["sourceKey"] = Pstr("`<source>:<scope>`."),
                ["path"] = Pstr("The file the server came from."),
                ["name"] = Pstr("The server name."),
                ["status"] = Pstr("`new`, `duplicate`, `unsupported`, `disabled`, or `invalid`."),
                ["reasonCode"] = PstrNullable("Why it is skipped: `duplicate-name`, `duplicate-definition`, `duplicate-in-scan`, `sse-unsupported`, `unknown-transport`, `disabled`, `incomplete`, or `bad-url`; null when new."),
                ["reason"] = PstrNullable("An English explanation of reasonCode, or null."),
                ["importable"] = Pbool("Whether the server can be imported."),
                ["warnings"] = Parr(Pstr("A note."), "What did not carry over exactly."),
                ["secrets"] = Parr(Ref("McpImportSecret"), "The literal secrets found, without values."),
                ["server"] = Ref("McpServerDto")
            }, new Dictionary<string, object?>
            {
                ["id"] = "cursor:user:github", ["source"] = "cursor", ["sourceName"] = "Cursor", ["scope"] = "user", ["sourceKey"] = "cursor:user",
                ["path"] = "/home/ada/.cursor/mcp.json", ["name"] = "github", ["status"] = "new", ["reasonCode"] = null, ["reason"] = null, ["importable"] = true,
                ["warnings"] = new object[0], ["secrets"] = new object[] { new Dictionary<string, object?> { ["field"] = "env", ["key"] = "GITHUB_TOKEN", ["reference"] = "${GITHUB_TOKEN}" } },
                ["server"] = new Dictionary<string, object?> { ["name"] = "github", ["transport"] = "stdio", ["command"] = "npx", ["args"] = new object[] { "-y", "@modelcontextprotocol/server-github" }, ["env"] = new object[] { "GITHUB_TOKEN=${GITHUB_TOKEN}" }, ["authType"] = "none", ["authSecretSet"] = false }
            }, description: "A server found in another tool's configuration.");

            s["McpImportCandidatesResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["projectDirectory"] = PstrNullable("The project directory scanned, or null for user files only."),
                ["sources"] = Parr(Ref("McpImportSourceReport"), "One report per known file."),
                ["candidates"] = Parr(Ref("McpImportCandidateDto"), "Every server found.")
            }, new Dictionary<string, object?> { ["projectDirectory"] = null, ["sources"] = new object[0], ["candidates"] = new object[0] });

            s["McpImportRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["sources"] = ParrNullable(Pstr("A source key or bare source id."), "Sources to import from."),
                ["candidates"] = ParrNullable(Pstr("A candidate id."), "When not empty, only these servers are imported."),
                ["includeSecrets"] = ParrNullable(Pstr("A candidate id."), "Servers whose literal secrets to copy."),
                ["decline"] = ParrNullable(Pstr("A source key or bare source id."), "Sources the user said no to."),
                ["dryRun"] = PboolNullable("Save and remember nothing (default false)."),
                ["remember"] = PboolNullable("Remember the answers (default true)."),
                ["projectDirectory"] = PstrNullable("An absolute project directory whose checked-in files to offer.")
            }, new Dictionary<string, object?> { ["sources"] = new object[] { "cursor" }, ["includeSecrets"] = new object[0], ["dryRun"] = false });

            s["McpImportResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["dryRun"] = Pbool("Whether nothing was saved."),
                ["imported"] = Parr(Ref("McpImportCandidateDto"), "The servers saved, or that would be."),
                ["skipped"] = Parr(Ref("McpImportCandidateDto"), "Selected servers not imported, with reasons."),
                ["declined"] = Parr(Pstr("A source key."), "Sources remembered as declined."),
                ["errors"] = Parr(Pstr("`path: reason`."), "Selected files that could not be read.")
            }, new Dictionary<string, object?> { ["dryRun"] = false, ["imported"] = new object[0], ["skipped"] = new object[0], ["declined"] = new object[0], ["errors"] = new object[0] });
        }
    }
}
