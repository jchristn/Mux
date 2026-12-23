namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;

    /// <summary>
    /// The text commands behind the terminal and desktop <c>/permissions</c> views: parsing an action word, parsing
    /// <c>add &lt;action&gt; &lt;tool&gt; [pattern]</c>, moving and removing rules by one-based position, and explaining which
    /// rule decides a typed subject.
    /// <para>Thread safety: stateless; the lists passed in are not synchronized.</para>
    /// </summary>
    public static class ApprovalRuleEditing
    {
        #region Public-Methods

        /// <summary>
        /// Parse an action word: <c>allow</c>, <c>ask</c>, <c>deny</c>, or <c>hard-deny</c> (also <c>harddeny</c>), any case.
        /// </summary>
        /// <param name="text">The word.</param>
        /// <param name="action">The action when parsed.</param>
        /// <param name="hard">True for <c>hard-deny</c>.</param>
        /// <returns>True when parsed.</returns>
        public static bool TryParseAction(string? text, out ApprovalRuleActionEnum action, out bool hard)
        {
            hard = false;
            action = ApprovalRuleActionEnum.Ask;
            switch ((text ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "allow":
                    action = ApprovalRuleActionEnum.Allow;
                    return true;
                case "ask":
                    return true;
                case "deny":
                    action = ApprovalRuleActionEnum.Deny;
                    return true;
                case "hard-deny":
                case "harddeny":
                    action = ApprovalRuleActionEnum.Deny;
                    hard = true;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Parse <c>&lt;action&gt; &lt;tool&gt; [pattern]</c>, where the pattern is the rest of the line (it may contain spaces)
        /// and may be wrapped in double quotes.
        /// </summary>
        /// <param name="argument">The text after <c>add</c>.</param>
        /// <param name="rule">The parsed rule, or null.</param>
        /// <param name="error">Why the text did not parse; empty on success.</param>
        /// <returns>True when parsed into a valid rule.</returns>
        public static bool TryParseAdd(string? argument, out ApprovalRule? rule, out string error)
        {
            rule = null;
            error = string.Empty;
            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 2)
            {
                error = "expected: add <allow|ask|deny|hard-deny> <tool> [pattern]";
                return false;
            }

            if (!TryParseAction(parts[0], out ApprovalRuleActionEnum action, out bool hard))
            {
                error = "unknown action '" + parts[0] + "' (use allow, ask, deny, or hard-deny)";
                return false;
            }

            string? pattern = parts.Length > 2 ? Unquote(parts[2]) : null;
            ApprovalRule candidate = new ApprovalRule(parts[1], pattern, action, hard);
            List<string> errors = ApprovalRuleValidator.Validate(new List<ApprovalRule?> { candidate });
            if (errors.Count > 0)
            {
                error = string.Join("; ", errors);
                return false;
            }

            rule = candidate;
            return true;
        }

        /// <summary>
        /// Move the rule at one one-based position to another, shifting the rules between.
        /// </summary>
        /// <param name="rules">The rules to change in place.</param>
        /// <param name="from">The one-based position of the rule to move.</param>
        /// <param name="to">Its new one-based position.</param>
        /// <returns>True when both positions were in range and the rule moved (or stayed, when equal).</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
        public static bool Move(List<ApprovalRule> rules, int from, int to)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (from < 1 || from > rules.Count || to < 1 || to > rules.Count) return false;
            ApprovalRule rule = rules[from - 1];
            rules.RemoveAt(from - 1);
            rules.Insert(to - 1, rule);
            return true;
        }

        /// <summary>
        /// Remove the rule at a one-based position.
        /// </summary>
        /// <param name="rules">The rules to change in place.</param>
        /// <param name="position">The one-based position.</param>
        /// <returns>The removed rule, or null when out of range.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
        public static ApprovalRule? RemoveAt(List<ApprovalRule> rules, int position)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (position < 1 || position > rules.Count) return null;
            ApprovalRule rule = rules[position - 1];
            rules.RemoveAt(position - 1);
            return rule;
        }

        /// <summary>
        /// Which rule decides a call of a tool with a typed subject (a command line, path, URL, and so on).
        /// </summary>
        /// <param name="rules">The rule set.</param>
        /// <param name="toolName">The tool name.</param>
        /// <param name="subjectText">The subject as a person would type it.</param>
        /// <param name="workingDirectory">The working directory for paths.</param>
        /// <param name="subject">The subject that was matched.</param>
        /// <returns>The deciding match, or null when no rule matches.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
        public static ApprovalRuleMatch? Explain(ApprovalRuleSet rules, string? toolName, string? subjectText, string? workingDirectory, out ApprovalSubject subject)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            subject = ApprovalSubjectBuilder.Build(toolName, ApprovalSubjectBuilder.ArgumentsFor(toolName, subjectText), workingDirectory);
            return rules.Evaluate(subject);
        }

        #endregion

        #region Private-Methods

        private static string Unquote(string text)
        {
            string trimmed = text.Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"') return trimmed.Substring(1, trimmed.Length - 2);
            return trimmed;
        }

        #endregion
    }
}
