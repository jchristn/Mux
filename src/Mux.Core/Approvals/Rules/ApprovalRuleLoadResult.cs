namespace Mux.Core.Approvals.Rules
{
    using System.Collections.Generic;

    /// <summary>
    /// The effective approval rules for a run, and the notes from building them (for example project allow rules
    /// skipped because the project is not trusted, or a project settings file that did not parse).
    /// <para>Thread safety: the rule set is synchronized; the warning list is not, and is filled once by the loader.</para>
    /// </summary>
    public sealed class ApprovalRuleLoadResult
    {
        #region Public-Members

        /// <summary>The effective rules: the user's, then the project's that apply. Never null.</summary>
        public ApprovalRuleSet Rules { get; }

        /// <summary>Human-readable notes about rules that were skipped or files that could not be read. Never null.</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>The number of project allow rules skipped because the project is not trusted.</summary>
        public int SkippedProjectAllowRules { get; set; } = 0;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRuleLoadResult"/> class.
        /// </summary>
        /// <param name="rules">The effective rules; null becomes an empty set.</param>
        public ApprovalRuleLoadResult(ApprovalRuleSet? rules)
        {
            Rules = rules ?? new ApprovalRuleSet();
        }

        #endregion
    }
}
