namespace Mux.Core.Approvals.Rules
{
    using System;
    using Mux.Core.Enums;

    /// <summary>
    /// The rule that decided a tool call, and its position in the evaluated rule set.
    /// <para>Thread safety: immutable.</para>
    /// </summary>
    public sealed class ApprovalRuleMatch
    {
        #region Public-Members

        /// <summary>The matching rule. Never null.</summary>
        public ApprovalRule Rule { get; }

        /// <summary>The zero-based position of the rule in the rule set it was evaluated in.</summary>
        public int Index { get; }

        /// <summary>The matching rule's action.</summary>
        public ApprovalRuleActionEnum Action => Rule.Action;

        /// <summary>True when the matching rule is a hard deny.</summary>
        public bool IsHardDeny => Rule.IsHardDeny;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRuleMatch"/> class.
        /// </summary>
        /// <param name="rule">The matching rule.</param>
        /// <param name="index">Its zero-based position; negative values become 0.</param>
        /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
        public ApprovalRuleMatch(ApprovalRule rule, int index)
        {
            Rule = rule ?? throw new ArgumentNullException(nameof(rule));
            Index = Math.Max(0, index);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The description used in events and messages, for example <c>#3 allow run_process "dotnet test *" (user)</c>.
        /// </summary>
        /// <returns>The description.</returns>
        public override string ToString()
        {
            return "#" + (Index + 1) + " " + Rule;
        }

        #endregion
    }
}
