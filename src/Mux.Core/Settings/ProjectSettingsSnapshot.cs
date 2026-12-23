namespace Mux.Core.Settings
{
    using System;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// The result of loading a project's settings file: where it is, whether it exists, what it holds, why it could not
    /// be read, and the project's trust level, so callers can apply "restrictive always, permissive only when trusted".
    /// <para>Thread safety: immutable apart from the mutable <see cref="Settings"/> model it carries.</para>
    /// </summary>
    public sealed class ProjectSettingsSnapshot
    {
        #region Public-Members

        /// <summary>The project root the file was looked up under. Never null; empty when no working directory was given.</summary>
        public string ProjectRoot { get; }

        /// <summary>The full path of <c>.mux/settings.json</c> under the root. Never null; empty when there is no root.</summary>
        public string FilePath { get; }

        /// <summary>True when the file exists (whether or not it parsed).</summary>
        public bool Exists { get; }

        /// <summary>The settings; empty defaults when the file is missing or does not parse. Never null.</summary>
        public ProjectSettings Settings { get; }

        /// <summary>Why the file could not be used (for example a JSON error), or null when it was read or is missing.</summary>
        public string? Error { get; }

        /// <summary>The project's recorded trust level.</summary>
        public ProjectTrustLevelEnum TrustLevel { get; }

        /// <summary>True when the project is fully trusted (<c>/trust all</c>), so permissive settings apply.</summary>
        public bool IsTrusted => TrustLevel == ProjectTrustLevelEnum.All;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ProjectSettingsSnapshot"/> class.
        /// </summary>
        /// <param name="projectRoot">The project root; null becomes empty.</param>
        /// <param name="filePath">The settings file path; null becomes empty.</param>
        /// <param name="exists">Whether the file exists.</param>
        /// <param name="settings">The settings; null becomes empty defaults.</param>
        /// <param name="error">Why the file could not be used, or null.</param>
        /// <param name="trustLevel">The project's trust level.</param>
        public ProjectSettingsSnapshot(string? projectRoot, string? filePath, bool exists, ProjectSettings? settings, string? error, ProjectTrustLevelEnum trustLevel)
        {
            ProjectRoot = projectRoot ?? string.Empty;
            FilePath = filePath ?? string.Empty;
            Exists = exists;
            Settings = settings ?? new ProjectSettings();
            Error = string.IsNullOrWhiteSpace(error) ? null : error;
            TrustLevel = trustLevel;
        }

        #endregion
    }
}
