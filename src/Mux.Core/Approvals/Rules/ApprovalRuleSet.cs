namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;

    /// <summary>
    /// An ordered list of approval rules and the matcher that applies them. The last matching rule decides a call,
    /// except that any matching hard deny decides it regardless of order. For commands, an allow rule must match every
    /// simple command of a compound line and never approves a substitution or a file redirection unless its pattern
    /// spells that out; deny and ask rules match when the whole line, any simple command, or any substituted command
    /// matches. Because <c>|</c> separates glob alternatives, a pipeline is allowed when each of its commands matches one
    /// alternative, for example <c>dotnet test *|tee *</c>.
    /// <para>Thread safety: reads and <see cref="Add"/> are synchronized, so a router may append a rule granted during a
    /// run while other calls evaluate.</para>
    /// </summary>
    public sealed class ApprovalRuleSet
    {
        #region Private-Members

        private readonly object _Sync = new object();
        private readonly List<ApprovalRule> _Rules = new List<ApprovalRule>();

        #endregion

        #region Public-Members

        /// <summary>An empty rule set, which matches nothing. A new instance each time.</summary>
        public static ApprovalRuleSet Empty => new ApprovalRuleSet();

        /// <summary>The number of rules.</summary>
        public int Count
        {
            get
            {
                lock (_Sync) return _Rules.Count;
            }
        }

        /// <summary>A snapshot copy of the rules, in order. Never null.</summary>
        public List<ApprovalRule> Rules
        {
            get
            {
                lock (_Sync) return new List<ApprovalRule>(_Rules);
            }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new, empty instance of the <see cref="ApprovalRuleSet"/> class.
        /// </summary>
        public ApprovalRuleSet()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRuleSet"/> class with rules, in order. Null entries
        /// are skipped.
        /// </summary>
        /// <param name="rules">The rules; null means none.</param>
        public ApprovalRuleSet(IEnumerable<ApprovalRule>? rules)
        {
            if (rules == null) return;
            foreach (ApprovalRule rule in rules)
            {
                if (rule != null) _Rules.Add(rule);
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Append a rule at the end, where it wins over earlier rules.
        /// </summary>
        /// <param name="rule">The rule.</param>
        /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
        public void Add(ApprovalRule rule)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            lock (_Sync) _Rules.Add(rule);
        }

        /// <summary>
        /// Find the rule that decides a call.
        /// </summary>
        /// <param name="subject">The call's subject.</param>
        /// <returns>The deciding match, or null when no rule matches.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="subject"/> is null.</exception>
        public ApprovalRuleMatch? Evaluate(ApprovalSubject subject)
        {
            if (subject == null) throw new ArgumentNullException(nameof(subject));
            List<ApprovalRule> rules = Rules;
            ApprovalRuleMatch? last = null;
            for (int i = 0; i < rules.Count; i++)
            {
                if (!Matches(rules[i], subject)) continue;
                ApprovalRuleMatch match = new ApprovalRuleMatch(rules[i], i);
                if (match.IsHardDeny) return match;
                last = match;
            }

            return last;
        }

        /// <summary>
        /// Whether one rule matches a call, applying the per-action command semantics described on the class.
        /// </summary>
        /// <param name="rule">The rule.</param>
        /// <param name="subject">The call's subject.</param>
        /// <returns>True when the rule matches.</returns>
        /// <exception cref="ArgumentNullException">Either argument is null.</exception>
        public static bool Matches(ApprovalRule rule, ApprovalSubject subject)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (subject == null) throw new ArgumentNullException(nameof(subject));
            if (!ApprovalGlob.IsMatch(subject.ToolName, rule.Tool, true)) return false;
            if (rule.Pattern == null) return true;

            ShellCommandAnalysis? command = subject.Command;
            if (command == null) return ApprovalGlob.IsMatch(subject.Canonical, rule.Pattern, subject.IgnoreCase);

            return rule.Action == ApprovalRuleActionEnum.Allow
                ? AllowMatchesCommand(rule.Pattern, command, subject.IgnoreCase)
                : RestrictMatchesCommand(rule.Pattern, command, subject.IgnoreCase);
        }

        #endregion

        #region Private-Methods

        private static bool AllowMatchesCommand(string pattern, ShellCommandAnalysis command, bool ignoreCase)
        {
            bool spellsSubstitution = pattern.Contains("$(", StringComparison.Ordinal) || pattern.Contains('`') || pattern.Contains("<(", StringComparison.Ordinal) || pattern.Contains(">(", StringComparison.Ordinal);
            bool spellsRedirection = pattern.Contains('>') || pattern.Contains('<');
            bool spellsOperator = pattern.Contains(';') || pattern.Contains('&');

            if (command.HasSubstitution && !spellsSubstitution) return false;
            if (command.HasFileRedirection && !spellsRedirection) return false;

            // A pattern that spells out the operators describes the whole line.
            if ((spellsOperator || spellsSubstitution) && ApprovalGlob.IsMatch(command.Normalized, pattern, ignoreCase)) return true;
            if (command.HasSubstitution) return false;
            if (command.Segments.Count == 0) return ApprovalGlob.IsMatch(command.Normalized, pattern, ignoreCase);

            foreach (string segment in command.Segments)
            {
                if (!ApprovalGlob.IsMatch(segment, pattern, ignoreCase)) return false;
            }

            return true;
        }

        private static bool RestrictMatchesCommand(string pattern, ShellCommandAnalysis command, bool ignoreCase)
        {
            if (ApprovalGlob.IsMatch(command.Normalized, pattern, ignoreCase)) return true;
            foreach (string segment in command.Segments)
            {
                if (ApprovalGlob.IsMatch(segment, pattern, ignoreCase)) return true;
            }

            foreach (string inner in command.Substitutions)
            {
                if (ApprovalGlob.IsMatch(inner, pattern, ignoreCase)) return true;
            }

            return false;
        }

        #endregion
    }
}
