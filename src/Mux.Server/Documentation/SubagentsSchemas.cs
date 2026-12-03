namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Subagents</c> operations.
    /// </summary>
    internal static class SubagentsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["SubagentDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Unique subagent name."),
                ["Description"] = Pstr("Short description surfaced to the model."),
                ["SystemPrompt"] = Pstr("System prompt for the isolated child run."),
                ["EndpointName"] = PstrNullable("Endpoint override, or null to inherit."),
                ["AllowedTools"] = Parr(Pstr("A tool-name glob."), "Tool-name globs the child is limited to."),
                ["MaxIterations"] = PintNullable("Iteration cap, or null to inherit."),
                ["Isolation"] = PstrNullable("Where the subagent works: null or none (shared tree) or worktree (its own git worktree on a mux/subagent/<name> branch).")
            }, new Dictionary<string, object?>
            {
                ["Name"] = "researcher", ["Description"] = "Reads code and answers questions.",
                ["SystemPrompt"] = "You are a read-only research agent.", ["EndpointName"] = null,
                ["AllowedTools"] = new object[] { "read_file", "grep" }, ["MaxIterations"] = 10
            });
        }
    }
}
