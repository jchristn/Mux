namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Worktrees;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over the git worktrees mux created for isolated runs (<c>/v3.0/api/worktrees</c>): a paged list, one
    /// worktree, prune the ones whose folders are gone or whose work is merged, and remove one. The repository is the
    /// one containing the <c>workingDirectory</c> query (default: the server's current directory); a worktree's id is
    /// its name.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class WorktreeRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/worktrees";

        private readonly WorktreeManager _Manager = new WorktreeManager();
        private readonly ListPager<WorktreeDto> _Pager = new ListPager<WorktreeDto>()
            .Sort("name", w => w.Name).Sort("createdUtc", w => w.CreatedUtc).Sort("kind", w => w.Kind)
            .Search(w => w.Name).Search(w => w.Branch);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.WorktreesApiDoc.Get, ListAsync);
            routes.Add(HttpMethod.POST, Base + "/prune", RouteOperationEnum.Write, Documentation.WorktreesApiDoc.Prune, PruneAsync);
            routes.Add(HttpMethod.GET, Base + "/{name}", RouteOperationEnum.Read, Documentation.WorktreesApiDoc.GetOne, GetAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{name}", RouteOperationEnum.Write, Documentation.WorktreesApiDoc.Delete, DeleteAsync);
        }

        #endregion

        #region Private-Methods

        private async Task ListAsync(HttpContextBase ctx)
        {
            List<WorktreeDto> items = await ListCoreAsync(ctx).ConfigureAwait(false);
            await Api.OkAsync(ctx, _Pager.Page(ctx, items)).ConfigureAwait(false);
        }

        private async Task GetAsync(HttpContextBase ctx)
        {
            string name = Api.Path(ctx, "name");
            List<WorktreeDto> items = await ListCoreAsync(ctx).ConfigureAwait(false);
            WorktreeDto? found = items.FirstOrDefault(w => String.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase) || String.Equals(w.Branch, name, StringComparison.Ordinal));
            if (found == null) throw new ResourceNotFoundException("No mux worktree is named '" + name + "'.");
            await Api.OkAsync(ctx, found).ConfigureAwait(false);
        }

        private async Task PruneAsync(HttpContextBase ctx)
        {
            string directory = ResolveDirectory(ctx);
            IReadOnlyList<string> removed;
            try
            {
                removed = await _Manager.PruneAsync(directory, ctx.Token).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                throw InvalidInputException.ForField("workingDirectory", "NotARepository", ex.Message);
            }

            await Api.OkAsync(ctx, new WorktreePruneResponse { Pruned = new List<string>(removed), Count = removed.Count }).ConfigureAwait(false);
        }

        private async Task DeleteAsync(HttpContextBase ctx)
        {
            string directory = ResolveDirectory(ctx);
            string name = Api.Path(ctx, "name");
            bool force = ListQueryParser.Bool(ctx, "force") ?? false;
            bool keepBranch = ListQueryParser.Bool(ctx, "keepBranch") ?? false;
            WorktreeInfo removed;
            try
            {
                removed = await _Manager.RemoveAsync(directory, name, force, keepBranch, ctx.Token).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                // Not found, or uncommitted changes or unmerged commits without force: the message says which.
                bool missing = ex.Message.IndexOf("no mux worktree", StringComparison.OrdinalIgnoreCase) >= 0 || ex.Message.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0;
                if (missing) throw new ResourceNotFoundException(ex.Message);
                throw new ConflictException(ErrorCodes.Conflict, ex.Message) { DetailCode = "WorktreeHasWork" };
            }

            await Api.OkAsync(ctx, WorktreeDto.FromInfo(removed)).ConfigureAwait(false);
        }

        private async Task<List<WorktreeDto>> ListCoreAsync(HttpContextBase ctx)
        {
            string directory = ResolveDirectory(ctx);
            try
            {
                IReadOnlyList<WorktreeInfo> worktrees = await _Manager.ListAsync(directory, ctx.Token).ConfigureAwait(false);
                return worktrees.Select(WorktreeDto.FromInfo).ToList();
            }
            catch (InvalidOperationException ex)
            {
                throw InvalidInputException.ForField("workingDirectory", "NotARepository", ex.Message);
            }
        }

        private static string ResolveDirectory(HttpContextBase ctx)
        {
            string? requested = Api.DecodedQuery(ctx, "workingDirectory");
            string directory = String.IsNullOrWhiteSpace(requested) ? Directory.GetCurrentDirectory() : requested;
            if (!Directory.Exists(directory)) throw InvalidInputException.ForField("workingDirectory", "NotFound", "workingDirectory does not exist: " + directory);
            return directory;
        }

        #endregion
    }
}
