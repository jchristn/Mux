namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;

    /// <summary>
    /// Validates and normalizes approval rule lists for the editors, the REST API, and settings loading.
    /// <para>Thread safety: stateless and safe to call concurrently.</para>
    /// </summary>
    public static class ApprovalRuleValidator
    {
        #region Public-Members

        /// <summary>The most rules one list may hold. Default 500.</summary>
        public const int MaxRules = 500;

        /// <summary>The longest description a rule may carry, in characters. Default 500.</summary>
        public const int MaxDescriptionLength = 500;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Check a rule list and describe every problem, one message per problem, each naming the rule by its
        /// one-based position (for example <c>rule 2: action must be allow, ask, or deny</c>).
        /// </summary>
        /// <param name="rules">The rules; null is treated as empty (valid).</param>
        /// <returns>The problems; empty when the list is valid. Never null.</returns>
        public static List<string> Validate(IReadOnlyList<ApprovalRule?>? rules)
        {
            List<string> errors = new List<string>();
            if (rules == null) return errors;
            if (rules.Count > MaxRules) errors.Add("at most " + MaxRules + " rules are allowed (got " + rules.Count + ")");
            for (int i = 0; i < rules.Count; i++)
            {
                string at = "rule " + (i + 1) + ": ";
                ApprovalRule? rule = rules[i];
                if (rule == null)
                {
                    errors.Add(at + "is null");
                    continue;
                }

                if (!Enum.IsDefined(typeof(ApprovalRuleActionEnum), rule.Action)) errors.Add(at + "action must be allow, ask, or deny");
                if (!ApprovalGlob.IsValid(rule.Tool, out string toolReason)) errors.Add(at + "tool " + toolReason);
                if (!ApprovalGlob.IsValid(rule.Pattern, out string patternReason)) errors.Add(at + "pattern " + patternReason);
                if (rule.Hard && rule.Action != ApprovalRuleActionEnum.Deny) errors.Add(at + "hard applies only to deny rules");
                if (rule.Description != null && rule.Description.Length > MaxDescriptionLength) errors.Add(at + "description is longer than " + MaxDescriptionLength + " characters");
            }

            return errors;
        }

        /// <summary>
        /// A normalized copy of a rule list: null entries dropped, every rule cloned, and its source set.
        /// </summary>
        /// <param name="rules">The rules; null yields an empty list.</param>
        /// <param name="source">The source to stamp on each copy.</param>
        /// <returns>The copy. Never null.</returns>
        public static List<ApprovalRule> NormalizeList(IEnumerable<ApprovalRule?>? rules, ApprovalRuleSourceEnum source)
        {
            List<ApprovalRule> result = new List<ApprovalRule>();
            if (rules == null) return result;
            foreach (ApprovalRule? rule in rules)
            {
                if (rule == null) continue;
                ApprovalRule copy = rule.Clone();
                copy.Source = source;
                result.Add(copy);
            }

            return result;
        }

        #endregion
    }
}
