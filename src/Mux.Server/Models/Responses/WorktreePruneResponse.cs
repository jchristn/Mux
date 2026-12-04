namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Answer of <c>POST /v3.0/api/worktrees/prune</c>.
    /// </summary>
    public sealed class WorktreePruneResponse
    {
        #region Public-Members

        /// <summary>The names of the worktrees removed. Never null.</summary>
        public List<string> Pruned
        {
            get { return _Pruned; }
            set { _Pruned = value ?? new List<string>(); }
        }

        /// <summary>How many worktrees were removed.</summary>
        public int Count { get; set; } = 0;

        #endregion

        #region Private-Members

        private List<string> _Pruned = new List<string>();

        #endregion
    }
}
