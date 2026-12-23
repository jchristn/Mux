namespace Mux.Core.Models
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Approvals.Rules;

    /// <summary>
    /// The project settings file, <c>.mux/settings.json</c> at the project root (the repository root, or the working
    /// directory outside a repository), usually checked in. It holds settings that belong to a project rather than a
    /// person. Each group documents what an untrusted project may do: restrictive settings apply always, and
    /// permissive ones only after the user trusts the project with <c>/trust</c>. Unknown properties are ignored, so
    /// newer groups do not break older readers. Load it with <see cref="Settings.ProjectSettingsLoader"/>.
    /// <para>Thread safety: a plain mutable model; not synchronized.</para>
    /// </summary>
    public sealed class ProjectSettings
    {
        #region Private-Members

        private List<ApprovalRule> _ApprovalRules = new List<ApprovalRule>();

        #endregion

        #region Public-Members

        /// <summary>
        /// The project's approval rules, evaluated after the user's own (so a project rule wins a tie). Deny and ask
        /// rules always apply; allow rules apply only when the project is trusted (<c>/trust all</c>). Never null.
        /// </summary>
        [JsonPropertyName("approvalRules"), JsonConverter(typeof(ApprovalRuleListConverter))]
        public List<ApprovalRule> ApprovalRules
        {
            get => _ApprovalRules;
            set => _ApprovalRules = value ?? new List<ApprovalRule>();
        }

        /// <summary>
        /// The project's verify command settings, or null (the default) to use the user's own. Running a command is
        /// permissive, so this applies only when the project is trusted (<c>/trust all</c>); an untrusted project's
        /// value is ignored. When it applies it replaces the user's <c>verify</c> group as a whole, but an explicit
        /// per-run choice (<c>mux print --verify</c> or <c>--no-verify</c>) still wins.
        /// </summary>
        [JsonPropertyName("verify")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public VerifySettings? Verify { get; set; } = null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new, empty instance of the <see cref="ProjectSettings"/> class.
        /// </summary>
        public ProjectSettings()
        {
        }

        #endregion
    }
}
