namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Saves a rule granted from an approval prompt ("always allow this tool" or "always allow this pattern") so it
    /// applies to later runs. <see cref="ApprovalRuleStore"/> writes it to the user's <c>settings.json</c>.
    /// </summary>
    public interface IApprovalRulePersister
    {
        /// <summary>
        /// Persist a rule.
        /// </summary>
        /// <param name="rule">The rule.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>True when written; false when an equivalent rule already decided the same calls.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        Task<bool> PersistAsync(ApprovalRule rule, CancellationToken token);
    }
}
