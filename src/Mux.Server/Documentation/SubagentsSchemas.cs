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
                ["id"] = PstrNullable("The stable record id (prefixed PrettyId); null on a create body."),
                ["revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["name"] = Pstr("Unique subagent name."),
                ["description"] = Pstr("Short description surfaced to the model."),
                ["systemPrompt"] = Pstr("System prompt for the isolated child run."),
                ["endpointName"] = PstrNullable("Endpoint override, or null to inherit."),
                ["allowedTools"] = Parr(Pstr("A tool-name glob."), "Tool-name globs the child is limited to."),
                ["maxIterations"] = PintNullable("Iteration cap, or null to inherit."),
                ["isolation"] = PstrNullable("Where the subagent works: null or none (shared tree) or worktree (its own git worktree on a mux/subagent/<name> branch).")
            }, new Dictionary<string, object?>
            {
                ["name"] = "researcher", ["description"] = "Reads code and answers questions.",
                ["systemPrompt"] = "You are a read-only research agent.", ["endpointName"] = null,
                ["allowedTools"] = new object[] { "read_file", "grep" }, ["maxIterations"] = 10
            });
        }
    }
}
