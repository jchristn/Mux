namespace Mux.Core.Endpoints.Routing
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The call kinds a routing rule's <c>callKind</c> condition can name.
    /// </summary>
    public static class RoutingCallKinds
    {
        #region Public-Members

        /// <summary>A call by the agent loop (the main run or a subagent).</summary>
        public const string Main = "main";

        /// <summary>A history-compaction call.</summary>
        public const string Compaction = "compaction";

        /// <summary>A large-file summary call.</summary>
        public const string Summary = "summary";

        /// <summary>A conversation-title call.</summary>
        public const string Title = "title";

        /// <summary>Every call kind, in display order.</summary>
        public static readonly IReadOnlyList<string> All = new[] { Main, Compaction, Summary, Title };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether a value names a known call kind (case ignored).
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>True when known.</returns>
        public static bool IsKnown(string? value)
        {
            if (String.IsNullOrWhiteSpace(value)) return false;
            foreach (string kind in All) if (String.Equals(kind, value.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        #endregion
    }
}
