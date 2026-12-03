namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Worktrees</c> operations.
    /// </summary>
    internal static class WorktreesSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["WorktreeDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("The worktree name (its folder under .git/mux-worktrees)."),
                ["Path"] = Pstr("The worktree folder."),
                ["Branch"] = Pstr("Its mux/ branch."),
                ["Head"] = Pstr("The commit the worktree is on."),
                ["BaseCommit"] = Pstr("The commit it was created from."),
                ["Kind"] = Pstr("What created it, for example subagent or job."),
                ["CreatedUtc"] = PstrNullable("When it was created (UTC)."),
                ["Exists"] = Pbool("Whether the folder still exists."),
                ["Dirty"] = Pbool("Whether it has uncommitted changes."),
                ["CommitsAhead"] = Pint("Commits on its branch since the base, or -1 when the base is unknown.")
            }, new Dictionary<string, object?> { ["Name"] = "subagent-reviewer", ["Path"] = "/src/app/.git/mux-worktrees/subagent-reviewer", ["Branch"] = "mux/subagent/reviewer", ["Head"] = "3f2a9c1", ["BaseCommit"] = "9b1e7d0", ["Kind"] = "subagent", ["CreatedUtc"] = "2026-10-08T12:00:00Z", ["Exists"] = true, ["Dirty"] = false, ["CommitsAhead"] = 2 });
        }
    }
}
