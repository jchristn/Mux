namespace Mux.Core.Settings
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Skills;
    using Mux.Core.Utility;

    /// <summary>
    /// Finds and reads a project's settings file, <c>.mux/settings.json</c> under the project root, located the same
    /// way project skills and trust are (<see cref="RepositoryRootLocator.FindProjectRoot"/>). A missing file yields
    /// empty settings; an unreadable or invalid one yields empty settings plus an <see cref="ProjectSettingsSnapshot.Error"/>,
    /// and is never rewritten. The trust level comes from the user's trusted-projects file.
    /// <para>Thread safety: stateless apart from its constructor arguments; safe to use concurrently.</para>
    /// </summary>
    public sealed class ProjectSettingsLoader
    {
        #region Public-Members

        /// <summary>The settings directory name under the project root.</summary>
        public const string DirectoryName = ".mux";

        /// <summary>The settings file name inside <see cref="DirectoryName"/>.</summary>
        public const string FileName = "settings.json";

        /// <summary>The largest project settings file read, in bytes; larger files are reported as an error. Default 1 MiB.</summary>
        public const long MaxFileBytes = 1024 * 1024;

        #endregion

        #region Private-Members

        private readonly Func<string?, ProjectTrustLevelEnum> _TrustLookup;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a loader that reads trust from the active configuration directory's trusted-projects file.
        /// </summary>
        public ProjectSettingsLoader()
            : this(null)
        {
        }

        /// <summary>
        /// Initializes a loader with a custom trust lookup (tests and embedders).
        /// </summary>
        /// <param name="trustLookup">Returns the trust level for a project root; null uses the trusted-projects file.</param>
        public ProjectSettingsLoader(Func<string?, ProjectTrustLevelEnum>? trustLookup)
        {
            _TrustLookup = trustLookup ?? (root => new ProjectTrustStore(SettingsLoader.GetTrustedProjectsPath()).GetLevel(root));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The settings file path for a working directory's project, or null when the directory is null or blank.
        /// </summary>
        /// <param name="workingDirectory">The working directory.</param>
        /// <returns>The path, which may not exist; or null.</returns>
        public static string? PathFor(string? workingDirectory)
        {
            string? root = RootFor(workingDirectory);
            return root == null ? null : Path.Combine(root, DirectoryName, FileName);
        }

        /// <summary>
        /// Load the project settings for a working directory. Never throws for a missing, unreadable, or invalid file.
        /// </summary>
        /// <param name="workingDirectory">The working directory; null or blank yields an empty snapshot.</param>
        /// <returns>The snapshot. Never null.</returns>
        public ProjectSettingsSnapshot Load(string? workingDirectory)
        {
            string? root = RootFor(workingDirectory);
            if (root == null) return new ProjectSettingsSnapshot(null, null, false, null, null, ProjectTrustLevelEnum.Unknown);
            string path = Path.Combine(root, DirectoryName, FileName);
            ProjectTrustLevelEnum trust = Trust(root);
            if (!File.Exists(path)) return new ProjectSettingsSnapshot(root, path, false, null, null, trust);

            try
            {
                if (new FileInfo(path).Length > MaxFileBytes)
                {
                    return new ProjectSettingsSnapshot(root, path, true, null, path + " is larger than " + MaxFileBytes + " bytes and was ignored.", trust);
                }

                return Parse(root, path, AtomicFile.ReadAllTextShared(path), trust);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return new ProjectSettingsSnapshot(root, path, true, null, "Could not read " + path + ": " + ex.Message, trust);
            }
        }

        /// <summary>
        /// Load the project settings for a working directory. Never throws for a missing, unreadable, or invalid file.
        /// </summary>
        /// <param name="workingDirectory">The working directory; null or blank yields an empty snapshot.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The snapshot. Never null.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<ProjectSettingsSnapshot> LoadAsync(string? workingDirectory, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string? root = RootFor(workingDirectory);
            if (root == null) return new ProjectSettingsSnapshot(null, null, false, null, null, ProjectTrustLevelEnum.Unknown);
            string path = Path.Combine(root, DirectoryName, FileName);
            ProjectTrustLevelEnum trust = Trust(root);
            if (!File.Exists(path)) return new ProjectSettingsSnapshot(root, path, false, null, null, trust);

            try
            {
                if (new FileInfo(path).Length > MaxFileBytes)
                {
                    return new ProjectSettingsSnapshot(root, path, true, null, path + " is larger than " + MaxFileBytes + " bytes and was ignored.", trust);
                }

                string json = await AtomicFile.ReadAllTextSharedAsync(path, token).ConfigureAwait(false);
                return Parse(root, path, json, trust);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return new ProjectSettingsSnapshot(root, path, true, null, "Could not read " + path + ": " + ex.Message, trust);
            }
        }

        #endregion

        #region Private-Methods

        private static string? RootFor(string? workingDirectory)
        {
            if (string.IsNullOrWhiteSpace(workingDirectory)) return null;
            try
            {
                return RepositoryRootLocator.FindProjectRoot(workingDirectory);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is NotSupportedException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        private ProjectTrustLevelEnum Trust(string root)
        {
            try
            {
                return _TrustLookup(root);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                return ProjectTrustLevelEnum.Unknown;
            }
        }

        private static ProjectSettingsSnapshot Parse(string root, string path, string json, ProjectTrustLevelEnum trust)
        {
            if (string.IsNullOrWhiteSpace(json)) return new ProjectSettingsSnapshot(root, path, true, null, null, trust);
            try
            {
                ProjectSettings? settings = ConfigJson.Deserialize<ProjectSettings>(json);
                return new ProjectSettingsSnapshot(root, path, true, settings, null, trust);
            }
            catch (JsonException ex)
            {
                return new ProjectSettingsSnapshot(root, path, true, null, path + " is not valid JSON and was ignored: " + ex.Message, trust);
            }
        }

        #endregion
    }
}
