namespace Test.Shared.Suites
{
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals.Rules;

    /// <summary>
    /// An approval rule persister that records what it saves and can be told to fail, for the router tests.
    /// </summary>
    internal sealed class RecordingApprovalRulePersister : IApprovalRulePersister
    {
        /// <summary>
        /// Copies of the rules saved so far, oldest first.
        /// </summary>
        public List<ApprovalRule> Saved { get; } = new List<ApprovalRule>();

        /// <summary>
        /// When true, the next save throws an <see cref="System.IO.IOException"/>.
        /// </summary>
        public bool Fail { get; set; }

        /// <summary>
        /// Record a copy of <paramref name="rule"/>, or throw when <see cref="Fail"/> is set.
        /// </summary>
        /// <param name="rule">The rule to save.</param>
        /// <param name="token">Ignored.</param>
        /// <returns>True.</returns>
        /// <exception cref="System.IO.IOException">Thrown when <see cref="Fail"/> is true.</exception>
        public Task<bool> PersistAsync(ApprovalRule rule, CancellationToken token)
        {
            if (Fail) throw new IOException("disk full");
            Saved.Add(rule.Clone());
            return Task.FromResult(true);
        }
    }
}
