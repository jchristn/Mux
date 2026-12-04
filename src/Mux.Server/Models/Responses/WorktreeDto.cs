namespace Mux.Server.Models
{
    using System;
    using Mux.Core.Worktrees;

    /// <summary>
    /// A mux git worktree, as listed by <c>GET /v3.0/api/worktrees</c>.
    /// </summary>
    public sealed class WorktreeDto
    {
        #region Public-Members

        /// <summary>The worktree name (its folder under <c>.git/mux-worktrees</c>), the path id of the worktree routes.</summary>
        public string Name { get; set; } = String.Empty;

        /// <summary>The worktree folder.</summary>
        public string Path { get; set; } = String.Empty;

        /// <summary>Its branch, or empty when detached.</summary>
        public string Branch { get; set; } = String.Empty;

        /// <summary>The commit the worktree is on.</summary>
        public string Head { get; set; } = String.Empty;

        /// <summary>The commit it was created from, when known.</summary>
        public string BaseCommit { get; set; } = String.Empty;

        /// <summary>What created it, for example <c>subagent</c> or <c>job</c>, when known.</summary>
        public string Kind { get; set; } = String.Empty;

        /// <summary>When it was created (UTC), when known.</summary>
        public DateTime? CreatedUtc { get; set; } = null;

        /// <summary>Whether the folder still exists.</summary>
        public bool Exists { get; set; } = false;

        /// <summary>Whether it has uncommitted changes.</summary>
        public bool Dirty { get; set; } = false;

        /// <summary>Commits on its branch since the base, or -1 when the base is unknown.</summary>
        public int CommitsAhead { get; set; } = -1;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Map a worktree.
        /// </summary>
        /// <param name="info">The worktree.</param>
        /// <returns>The DTO.</returns>
        /// <exception cref="ArgumentNullException">info is null.</exception>
        public static WorktreeDto FromInfo(WorktreeInfo info)
        {
            if (info == null) throw new ArgumentNullException(nameof(info));
            return new WorktreeDto
            {
                Name = info.Name,
                Path = info.Path,
                Branch = info.Branch,
                Head = info.Head,
                BaseCommit = info.BaseCommit,
                Kind = info.Kind,
                CreatedUtc = info.CreatedUtc,
                Exists = info.Exists,
                Dirty = info.Dirty,
                CommitsAhead = info.CommitsAhead
            };
        }

        #endregion
    }
}
