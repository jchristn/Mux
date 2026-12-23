namespace Mux.Desktop.Views
{
    using Mux.Core.Models;

    /// <summary>
    /// One row of the routing rules table: the rule and its zero-based position in the profile.
    /// </summary>
    public sealed class RoutingRuleRow
    {
        /// <summary>
        /// Instantiate the row.
        /// </summary>
        /// <param name="index">The zero-based position.</param>
        /// <param name="rule">The rule. Required.</param>
        public RoutingRuleRow(int index, RoutingRule rule)
        {
            Index = index;
            Rule = rule;
        }

        /// <summary>The zero-based position in the profile.</summary>
        public int Index { get; }

        /// <summary>The rule. Never null.</summary>
        public RoutingRule Rule { get; }
    }
}
