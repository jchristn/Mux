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
                ["name"] = Pstr("The worktree name (its folder under .git/mux-worktrees)."),
                ["path"] = Pstr("The worktree folder."),
                ["branch"] = Pstr("Its mux/ branch."),
                ["head"] = Pstr("The commit the worktree is on."),
                ["baseCommit"] = Pstr("The commit it was created from."),
                ["kind"] = Pstr("What created it, for example subagent or job."),
                ["createdUtc"] = PstrNullable("When it was created (UTC)."),
                ["exists"] = Pbool("Whether the folder still exists."),
                ["dirty"] = Pbool("Whether it has uncommitted changes."),
                ["commitsAhead"] = Pint("Commits on its branch since the base, or -1 when the base is unknown.")
            }, new Dictionary<string, object?> { ["name"] = "subagent-reviewer", ["path"] = "/src/app/.git/mux-worktrees/subagent-reviewer", ["branch"] = "mux/subagent/reviewer", ["head"] = "3f2a9c1", ["baseCommit"] = "9b1e7d0", ["kind"] = "subagent", ["createdUtc"] = "2026-10-08T12:00:00Z", ["exists"] = true, ["dirty"] = false, ["commitsAhead"] = 2 });

            s["WorktreePruneResponse"] = Obj(new Dictionary<string, M>
            {
                ["pruned"] = Parr(Pstr("A worktree name."), "The worktrees removed."),
                ["count"] = Pint("How many were removed.")
            }, new Dictionary<string, object?> { ["pruned"] = new[] { "subagent-reviewer" }, ["count"] = 1 });
        }
    }
}
