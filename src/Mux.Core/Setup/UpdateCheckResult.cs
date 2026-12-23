namespace Mux.Core.Setup
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The outcome of an update check: the running and latest versions, whether an update is available, how this
    /// install updates, and any error. A check never installs anything.
    /// <para>Thread safety: not thread-safe while being built; read-only use is safe.</para>
    /// </summary>
    public class UpdateCheckResult
    {
        #region Public-Members

        /// <summary>The running version. Never null.</summary>
        [JsonPropertyName("currentVersion")]
        public string CurrentVersion { get; set; } = string.Empty;

        /// <summary>The latest release's version, or null when it is not known (never checked, or the check failed).</summary>
        [JsonPropertyName("latestVersion")]
        public string? LatestVersion { get; set; } = null;

        /// <summary>True when <see cref="LatestVersion"/> is newer than <see cref="CurrentVersion"/>.</summary>
        [JsonPropertyName("updateAvailable")]
        public bool UpdateAvailable { get; set; } = false;

        /// <summary>When the latest version was learned, or null when never.</summary>
        [JsonPropertyName("checkedUtc")]
        public DateTime? CheckedUtc { get; set; } = null;

        /// <summary>The latest release's page, or null.</summary>
        [JsonPropertyName("releaseUrl")]
        public string? ReleaseUrl { get; set; } = null;

        /// <summary>Why the check failed, or null when it did not.</summary>
        [JsonPropertyName("error")]
        public string? Error { get; set; } = null;

        /// <summary>The install method's stable name, for example <c>install-script</c> or <c>homebrew</c>. Never null.</summary>
        [JsonPropertyName("installMethod")]
        public string InstallMethod { get; set; } = "unknown";

        /// <summary>True when <c>mux update</c> replaces this install itself.</summary>
        [JsonPropertyName("canSelfUpdate")]
        public bool CanSelfUpdate { get; set; } = false;

        /// <summary>The command that updates this install, or null when the update is a download from <see cref="ReleaseUrl"/>.</summary>
        [JsonPropertyName("updateCommand")]
        public string? UpdateCommand { get; set; } = null;

        #endregion

        #region Public-Methods

        /// <summary>
        /// A result for an install and a known latest version, working out whether the latest is newer.
        /// </summary>
        /// <param name="install">The install. Required.</param>
        /// <param name="currentVersion">The running version. Required.</param>
        /// <param name="latestVersion">The latest version, or null when unknown.</param>
        /// <param name="checkedUtc">When it was learned, or null.</param>
        /// <param name="releaseUrl">The release page, or null.</param>
        /// <returns>The result.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="install"/> or <paramref name="currentVersion"/> is null.</exception>
        public static UpdateCheckResult For(InstallInfo install, string currentVersion, string? latestVersion, DateTime? checkedUtc, string? releaseUrl)
        {
            ArgumentNullException.ThrowIfNull(install);
            ArgumentNullException.ThrowIfNull(currentVersion);
            bool newer = ReleaseVersion.TryParse(latestVersion, out ReleaseVersion? latest)
                && ReleaseVersion.TryParse(currentVersion, out ReleaseVersion? current)
                && latest != null
                && latest.IsNewerThan(current);
            return new UpdateCheckResult
            {
                CurrentVersion = currentVersion,
                LatestVersion = latestVersion,
                UpdateAvailable = newer,
                CheckedUtc = checkedUtc,
                ReleaseUrl = releaseUrl,
                InstallMethod = install.MethodName,
                CanSelfUpdate = install.CanSelfUpdate,
                UpdateCommand = install.UpdateCommand
            };
        }

        #endregion
    }
}
