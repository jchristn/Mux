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
                ["Name"] = Pstr("Optional name."),
                ["Event"] = Pstr("Lifecycle event: `session-start`, `user-prompt-submit`, or `session-end`."),
                ["Command"] = Pstr("Executable to run."),
                ["Args"] = Parr(Pstr("An argument."), "Command arguments."),
                ["Blocking"] = Pbool("Whether a non-zero exit vetoes a vetoable event."),
                ["TimeoutMs"] = Pint("Per-run timeout in milliseconds.")
            }, new Dictionary<string, object?> { ["Name"] = "log-start", ["Event"] = "session-start", ["Command"] = "echo", ["Args"] = new object[] { "started" }, ["Blocking"] = false, ["TimeoutMs"] = 15000 });

            s["CustomCommandDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Slash-command name (no leading slash)."),
                ["Description"] = Pstr("Short description."),
                ["Command"] = Pstr("Executable to run."),
                ["Args"] = Parr(Pstr("An argument."), "Command arguments."),
                ["TimeoutMs"] = Pint("Per-run timeout in milliseconds.")
            }, new Dictionary<string, object?> { ["Name"] = "build", ["Description"] = "Build the solution", ["Command"] = "dotnet", ["Args"] = new object[] { "build" }, ["TimeoutMs"] = 30000 });

            s["PluginConfigDto"] = Obj(new Dictionary<string, M>
            {
                ["Hooks"] = Parr(Ref("HookDto"), "Event hooks."),
                ["Commands"] = Parr(Ref("CustomCommandDto"), "Custom commands.")
            }, new Dictionary<string, object?> { ["Hooks"] = new object[0], ["Commands"] = new object[0] });
        }
    }
}
