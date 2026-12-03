namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Worktrees</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class WorktreesApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/worktrees</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Get = m => Sec(Init(m, ApiDocTags.Worktrees,
            "List isolated worktrees",
            "Returns the worktrees mux created under `.git/mux-worktrees` for the repository containing `workingDirectory`, with each one's branch, base commit, commits ahead, and whether it has uncommitted changes. 400 outside a git repository.",
            operationId: "listWorktrees"))
            .WithParameter(Query("workingDirectory", "A folder inside the repository. Defaults to the server's current directory.", false, M.String()))
            .WithResponse(200, OkList("WorktreeDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/worktrees/prune</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Prune = m => Sec(Init(m, ApiDocTags.Worktrees,
            "Prune unchanged worktrees",
            "Removes worktrees (and their branches) that have no commits and no uncommitted changes, and forgets worktrees whose folder is already gone. Returns the names removed. Worktrees holding work are never touched.",
            operationId: "pruneWorktrees"))
            .WithParameter(Query("workingDirectory", "A folder inside the repository.", false, M.String()))
            .WithResponse(200, RespJson("The names of the removed worktrees.", new M { Type = "object", Description = "A self-describing list envelope.", Properties = new Dictionary<string, M> { ["Items"] = M.CreateArray(Pstr("A worktree name.")), ["Count"] = Pint("The number of items.") } }))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/worktrees</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Worktrees,
            "Remove a worktree",
            "Removes one worktree by `name` (its name, `mux/` branch, or path). Refuses with 409 when it has uncommitted changes or unmerged commits, unless `force=true` (discard) or `keepBranch=true` (keep the branch). 404 when no worktree matches.",
            operationId: "removeWorktree"))
            .WithParameter(Query("name", "The worktree name, branch, or path.", true))
            .WithParameter(Query("force", "`true` to discard uncommitted changes and unmerged commits.", false, M.String()))
            .WithParameter(Query("keepBranch", "`true` to remove the folder but keep the branch.", false, M.String()))
            .WithParameter(Query("workingDirectory", "A folder inside the repository.", false, M.String()))
            .WithResponse(200, Ok("WorktreeDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound())
            .WithResponse(409, BadRequest());
    }
}
