namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Text.Json.Serialization;
    using Mux.Core.Enums;

    /// <summary>
    /// One approval rule: which tool calls it matches (<see cref="Tool"/> and optional <see cref="Pattern"/>) and what
    /// happens to them (<see cref="Action"/>). Rules are evaluated in order and the last match wins, except that a
    /// matching <see cref="Hard"/> deny always wins. See <c>docs/CONFIG.md</c> (approval rules).
    /// <para>Thread safety: a plain mutable model; do not mutate a rule while a rule set that holds it is evaluating.</para>
    /// </summary>
    public sealed class ApprovalRule
    {
        #region Private-Members

        private string _Tool = "*";
        private string? _Pattern = null;
        private string? _Description = null;

        #endregion

        #region Public-Members

        /// <summary>
        /// The tool name or glob the rule applies to, for example <c>run_process</c>, <c>*_file</c>, <c>github.*</c>
        /// (an MCP server's tools), or <c>*</c>. <c>*</c> and <c>?</c> are wildcards and <c>|</c> separates
        /// alternatives. Compared case-insensitively. Never null; blank becomes <c>*</c>. Default <c>*</c>.
        /// </summary>
        [JsonPropertyName("tool")]
        public string Tool
        {
            get => _Tool;
            set => _Tool = string.IsNullOrWhiteSpace(value) ? "*" : value.Trim();
        }

        /// <summary>
        /// An optional glob over the call's canonical subject (see <see cref="ApprovalSubjectBuilder"/>): the command
        /// line for <c>run_process</c>, the relative path for file tools, the host for <c>web_retrieve</c>, and so on.
        /// <c>*</c> matches any run of characters including spaces and slashes, <c>?</c> one character, and <c>|</c>
        /// separates alternatives. Null or blank matches every call of the tool. Default null.
        /// </summary>
        [JsonPropertyName("pattern")]
        public string? Pattern
        {
            get => _Pattern;
            set => _Pattern = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// What the rule does to a call it matches. Default <see cref="ApprovalRuleActionEnum.Ask"/>.
        /// </summary>
        [JsonPropertyName("action")]
        public ApprovalRuleActionEnum Action { get; set; } = ApprovalRuleActionEnum.Ask;

        /// <summary>
        /// Only for deny rules: when true the deny wins over every other rule, over remembered grants, and over the
        /// auto-approve policy (<c>--yolo</c>). Ignored on allow and ask rules. Default false.
        /// </summary>
        [JsonPropertyName("hard")]
        public bool Hard { get; set; } = false;

        /// <summary>
        /// An optional note shown next to the rule in editors and in approval messages. Null when unset.
        /// </summary>
        [JsonPropertyName("description")]
        public string? Description
        {
            get => _Description;
            set => _Description = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// Where the rule came from. Set by the loader; never read from or written to a file.
        /// Default <see cref="ApprovalRuleSourceEnum.User"/>.
        /// </summary>
        [JsonIgnore]
        public ApprovalRuleSourceEnum Source { get; set; } = ApprovalRuleSourceEnum.User;

        /// <summary>
        /// True when this is a deny rule marked <see cref="Hard"/>.
        /// </summary>
        [JsonIgnore]
        public bool IsHardDeny => Hard && Action == ApprovalRuleActionEnum.Deny;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRule"/> class that asks for every tool.
        /// </summary>
        public ApprovalRule()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRule"/> class.
        /// </summary>
        /// <param name="tool">The tool name or glob; blank means every tool.</param>
        /// <param name="pattern">The subject glob, or null for every call of the tool.</param>
        /// <param name="action">What the rule does.</param>
        /// <param name="hard">Whether a deny is hard.</param>
        public ApprovalRule(string tool, string? pattern, ApprovalRuleActionEnum action, bool hard = false)
        {
            Tool = tool;
            Pattern = pattern;
            Action = action;
            Hard = hard;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// A copy of the rule, including its <see cref="Source"/>.
        /// </summary>
        /// <returns>The copy.</returns>
        public ApprovalRule Clone()
        {
            return new ApprovalRule(_Tool, _Pattern, Action, Hard) { Description = _Description, Source = Source };
        }

        /// <summary>
        /// A short, stable description for messages, events, and logs, for example
        /// <c>allow run_process "dotnet test *" (user)</c>.
        /// </summary>
        /// <returns>The description.</returns>
        public override string ToString()
        {
            string action = Action == ApprovalRuleActionEnum.Allow ? "allow" : Action == ApprovalRuleActionEnum.Deny ? (Hard ? "hard deny" : "deny") : "ask";
            string pattern = _Pattern == null ? string.Empty : " \"" + _Pattern + "\"";
            string source = Source == ApprovalRuleSourceEnum.Project ? "project" : Source == ApprovalRuleSourceEnum.Session ? "session" : "user";
            return action + " " + _Tool + pattern + " (" + source + ")";
        }

        /// <summary>
        /// True when both rules match the same calls with the same effect (tool, pattern, action, hard), ignoring
        /// description and source. Tool names compare case-insensitively, patterns ordinally.
        /// </summary>
        /// <param name="other">The other rule; null is never the same.</param>
        /// <returns>True when equivalent.</returns>
        public bool IsEquivalentTo(ApprovalRule? other)
        {
            if (other == null) return false;
            return string.Equals(_Tool, other._Tool, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_Pattern, other._Pattern, StringComparison.Ordinal)
                && Action == other.Action
                && IsHardDeny == other.IsHardDeny;
        }

        #endregion
    }
}
