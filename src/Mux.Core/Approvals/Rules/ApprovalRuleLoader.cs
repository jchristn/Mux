namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Builds the effective approval rules for a run: the user's rules from <c>settings.json</c>, then the project's
    /// from <c>.mux/settings.json</c>. Project deny and ask rules always apply; project allow rules apply only when the
    /// project is trusted (<c>/trust all</c>), so an untrusted checkout can only tighten approvals, never loosen them.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class ApprovalRuleLoader
    {
        #region Public-Methods

        /// <summary>
        /// Combine user and project rules.
        /// </summary>
        /// <param name="userRules">The user's rules; null means none.</param>
        /// <param name="project">The project settings snapshot; null means no project rules.</param>
        /// <returns>The effective rules and notes. Never null.</returns>
        public static ApprovalRuleLoadResult Combine(IEnumerable<ApprovalRule?>? userRules, ProjectSettingsSnapshot? project)
        {
            List<ApprovalRule> combined = ApprovalRuleValidator.NormalizeList(userRules, ApprovalRuleSourceEnum.User);
            ApprovalRuleLoadResult result = new ApprovalRuleLoadResult(null);
            if (project != null)
            {
                if (project.Error != null) result.Warnings.Add(project.Error);
                foreach (ApprovalRule rule in ApprovalRuleValidator.NormalizeList(project.Settings.ApprovalRules, ApprovalRuleSourceEnum.Project))
                {
                    if (rule.Action == ApprovalRuleActionEnum.Allow && !project.IsTrusted)
                    {
                        result.SkippedProjectAllowRules++;
                        continue;
                    }

                    combined.Add(rule);
                }

                if (result.SkippedProjectAllowRules > 0)
                {
                    result.Warnings.Add(result.SkippedProjectAllowRules + " project allow rule(s) in " + project.FilePath + " were skipped because the project is not trusted. Run /trust all to apply them.");
                }
            }

            foreach (ApprovalRule rule in combined) result.Rules.Add(rule);
            return result;
        }

        /// <summary>
        /// Load the effective rules for a working directory from the active configuration directory and the project.
        /// Never throws for missing or invalid files.
        /// </summary>
        /// <param name="settings">The user's settings, or null to load them from the active configuration directory.</param>
        /// <param name="workingDirectory">The run's working directory; null or blank skips project rules.</param>
        /// <param name="projectLoader">The project settings loader; null uses one that reads the trusted-projects file.</param>
        /// <returns>The effective rules and notes. Never null.</returns>
        public static ApprovalRuleLoadResult Load(MuxSettings? settings, string? workingDirectory, ProjectSettingsLoader? projectLoader = null)
        {
            MuxSettings user = settings ?? SafeLoadSettings();
            ProjectSettingsSnapshot project = (projectLoader ?? new ProjectSettingsLoader()).Load(workingDirectory);
            return Combine(user.ApprovalRules, project);
        }

        /// <summary>
        /// The rule that decides a tool call, described as in events (<c>#2 ask read_file ".env*" (user)</c>), for a
        /// prompt to say which rule asked. Never throws for missing or invalid files.
        /// </summary>
        /// <param name="settings">The user's settings, or null to load them.</param>
        /// <param name="workingDirectory">The run's working directory; null or blank skips project rules.</param>
        /// <param name="toolName">The tool name.</param>
        /// <param name="argumentsJson">The call's JSON arguments.</param>
        /// <returns>The description, or null when no rule matches.</returns>
        public static string? DescribeMatch(MuxSettings? settings, string? workingDirectory, string? toolName, string? argumentsJson)
        {
            ApprovalRuleSet rules = Load(settings, workingDirectory).Rules;
            if (rules.Count == 0) return null;
            return rules.Evaluate(ApprovalSubjectBuilder.Build(toolName, argumentsJson, workingDirectory))?.ToString();
        }

        #endregion

        #region Private-Methods

        private static MuxSettings SafeLoadSettings()
        {
            try
            {
                return SettingsLoader.LoadSettings();
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException || ex is ConfigFileJsonException)
            {
                return new MuxSettings();
            }
        }

        #endregion
    }
}
