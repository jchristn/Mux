namespace Mux.Desktop.Views
{
    using System;
    using Mux.Core.Approvals.Rules;

    /// <summary>
    /// One row of the approval rules table: a user rule and its one-based position.
    /// </summary>
    public sealed class ApprovalRuleRow
    {
        /// <summary>The one-based position of the rule in the user's list.</summary>
        public int Position { get; }

        /// <summary>The rule. Never null.</summary>
        public ApprovalRule Rule { get; }

        /// <summary>
        /// Instantiate a row.
        /// </summary>
        /// <param name="position">The one-based position.</param>
        /// <param name="rule">The rule. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="rule"/> is null.</exception>
        public ApprovalRuleRow(int position, ApprovalRule rule)
        {
            Position = position;
            Rule = rule ?? throw new ArgumentNullException(nameof(rule));
        }
    }
}
