namespace Mux.Server.Models
{
    using System;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;

    /// <summary>
    /// One approval rule on the wire (<c>/v3.0/api/settings/approval-rules</c>).
    /// </summary>
    public sealed class ApprovalRuleDto
    {
        /// <summary>The tool name or glob (<c>*</c>, <c>?</c>, <c>|</c>); blank means every tool.</summary>
        public string Tool { get; set; } = "*";

        /// <summary>The optional subject glob; null or blank matches every call of the tool.</summary>
        public string? Pattern { get; set; }

        /// <summary><c>allow</c>, <c>ask</c>, or <c>deny</c>.</summary>
        public string Action { get; set; } = "ask";

        /// <summary>For deny rules: wins over every other rule and over auto-approve. Default false.</summary>
        public bool Hard { get; set; } = false;

        /// <summary>An optional note, or null.</summary>
        public string? Description { get; set; }

        /// <summary>Read-only: <c>user</c> or <c>project</c>. Ignored on write.</summary>
        public string Source { get; set; } = "user";

        /// <summary>Read-only: false for a project allow rule skipped because the project is not trusted. Ignored on write.</summary>
        public bool Applied { get; set; } = true;

        /// <summary>
        /// Project a rule onto the wire.
        /// </summary>
        /// <param name="rule">The rule. Required.</param>
        /// <param name="applied">Whether the rule applies.</param>
        /// <returns>The DTO.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="rule"/> is null.</exception>
        public static ApprovalRuleDto From(ApprovalRule rule, bool applied = true)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            return new ApprovalRuleDto
            {
                Tool = rule.Tool,
                Pattern = rule.Pattern,
                Action = rule.Action == ApprovalRuleActionEnum.Allow ? "allow" : rule.Action == ApprovalRuleActionEnum.Deny ? "deny" : "ask",
                Hard = rule.Hard,
                Description = rule.Description,
                Source = rule.Source == ApprovalRuleSourceEnum.Project ? "project" : "user",
                Applied = applied
            };
        }

        /// <summary>
        /// Convert to a rule, or report why the action is not valid.
        /// </summary>
        /// <param name="error">Why the DTO is not valid; empty on success.</param>
        /// <returns>The rule, or null when <see cref="Action"/> is not <c>allow</c>, <c>ask</c>, or <c>deny</c>.</returns>
        public ApprovalRule? ToRule(out string error)
        {
            error = string.Empty;
            string action = (Action ?? string.Empty).Trim().ToLowerInvariant();
            if (action != "allow" && action != "ask" && action != "deny")
            {
                error = "action must be allow, ask, or deny (got '" + Action + "')";
                return null;
            }

            ApprovalRuleEditing.TryParseAction(action, out ApprovalRuleActionEnum parsed, out bool _);
            return new ApprovalRule(Tool ?? string.Empty, Pattern, parsed, Hard) { Description = Description };
        }
    }
}
