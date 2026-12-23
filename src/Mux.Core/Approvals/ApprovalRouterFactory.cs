namespace Mux.Core.Approvals
{
    using System;
    using Mux.Core.Agent;
    using Mux.Core.Approvals.Rules;

    /// <summary>
    /// Creates the approval router for an agent run from its options: the policy, the AutoSafe allowlist, and the
    /// approval rules (given in the options, or loaded from the user's settings and the project's
    /// <c>.mux/settings.json</c>).
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class ApprovalRouterFactory
    {
        #region Public-Methods

        /// <summary>
        /// Create the router for a run.
        /// </summary>
        /// <param name="options">The run options.</param>
        /// <returns>The router.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        public static ApprovalRouter Create(AgentLoopOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (options.ApprovalRules != null)
            {
                return new ApprovalRouter(options.ApprovalPolicy, options.AutoSafeApprovalAllowlist, options.ApprovalRules, options.WorkingDirectory, options.ApprovalRulePersister);
            }

            ApprovalRuleLoadResult loaded = ApprovalRuleLoader.Load(options.MuxSettings, options.WorkingDirectory);
            return new ApprovalRouter(options.ApprovalPolicy, options.AutoSafeApprovalAllowlist, loaded.Rules, options.WorkingDirectory, new ApprovalRuleStore());
        }

        #endregion
    }
}
