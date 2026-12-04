namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Plugins</c> operations.
    /// </summary>
    internal static class PluginsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["HookDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("The stable record id (prefixed PrettyId); null on a create body."),
                ["revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["name"] = Pstr("Optional name."),
                ["event"] = Pstr("Hook event: `session-start`, `user-prompt-submit`, `session-end`, `pre-tool-use`, `post-tool-use`, or `stop`."),
                ["matcher"] = Pstr("Tool-name glob for pre-tool-use and post-tool-use hooks (alternatives separated by |); empty matches every tool."),
                ["command"] = Pstr("Executable to run."),
                ["args"] = Parr(Pstr("An argument."), "Command arguments."),
                ["blocking"] = Pbool("Whether a non-zero exit vetoes a vetoable event."),
                ["timeoutMs"] = Pint("Per-run timeout in milliseconds.")
            }, new Dictionary<string, object?> { ["name"] = "log-start", ["event"] = "session-start", ["command"] = "echo", ["args"] = new object[] { "started" }, ["blocking"] = false, ["timeoutMs"] = 15000 });

            s["CustomCommandDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("The stable record id (prefixed PrettyId); null on a create body."),
                ["revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["name"] = Pstr("Slash-command name (no leading slash)."),
                ["description"] = Pstr("Short description."),
                ["command"] = Pstr("Executable to run."),
                ["args"] = Parr(Pstr("An argument."), "Command arguments."),
                ["timeoutMs"] = Pint("Per-run timeout in milliseconds.")
            }, new Dictionary<string, object?> { ["name"] = "build", ["description"] = "Build the solution", ["command"] = "dotnet", ["args"] = new object[] { "build" }, ["timeoutMs"] = 30000 });
        }
    }
}
