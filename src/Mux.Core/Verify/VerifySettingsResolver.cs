namespace Mux.Core.Verify
{
    using System;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Picks the verify settings a run uses: the caller's (the user's <c>verify</c> group, or a per-run override), or
    /// a trusted project's <c>.mux/settings.json</c> <c>verify</c> group in their place. Every surface runs through
    /// <see cref="CreateStep"/>, so a project behaves the same in the terminal, the desktop app, the server, and jobs.
    /// <para>Thread safety: stateless; safe to call from any thread.</para>
    /// </summary>
    public static class VerifySettingsResolver
    {
        #region Public-Methods

        /// <summary>
        /// Resolves the verify settings for a run.
        /// </summary>
        /// <param name="configured">The caller's verify settings. Null means verify is off for this run (a subagent,
        /// or <c>--no-verify</c>), and stays off whatever the project says.</param>
        /// <param name="workingDirectory">The run's working directory, used to find the project. Null or empty skips
        /// the project.</param>
        /// <param name="allowProject">False when the caller chose the command explicitly for this run, so the project
        /// may not replace it.</param>
        /// <param name="loader">The project settings loader, or null for the default (the user's trust store).</param>
        /// <returns>The settings to use, or null for verify off.</returns>
        public static VerifySettings? Resolve(VerifySettings? configured, string? workingDirectory, bool allowProject, ProjectSettingsLoader? loader)
        {
            if (configured == null) return null;
            if (!allowProject || string.IsNullOrWhiteSpace(workingDirectory)) return configured;

            ProjectSettingsSnapshot project = (loader ?? new ProjectSettingsLoader()).Load(workingDirectory);
            VerifySettings? fromProject = project.Settings.Verify;
            if (fromProject == null || !project.IsTrusted) return configured;
            return fromProject.Clone();
        }

        /// <summary>
        /// Builds the run's verify step from its options, or returns null when verify is off: no settings, no command,
        /// or the read-only posture (plan mode).
        /// </summary>
        /// <param name="options">The run's options.</param>
        /// <param name="loader">The project settings loader, or null for the default.</param>
        /// <returns>The step, or null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
        public static VerifyStep? CreateStep(AgentLoopOptions options, ProjectSettingsLoader? loader)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (options.SandboxPosture == SandboxPostureEnum.ReadOnly) return null;
            VerifySettings? settings = Resolve(options.Verify, options.WorkingDirectory, options.ProjectVerify, loader);
            return settings != null && settings.Enabled ? new VerifyStep(settings, options.WorkingDirectory) : null;
        }

        #endregion
    }
}
