namespace Mux.Core.Setup
{
    using System;
    using System.Net.Http;

    /// <summary>
    /// What <see cref="UpdateService"/> works with. Every member has a production default; tests point
    /// <see cref="BaseUrl"/> at a feed on <c>127.0.0.1</c> and supply their own key.
    /// <para>Thread safety: not thread-safe while being built; read-only use is safe.</para>
    /// </summary>
    public class UpdateServiceOptions
    {
        #region Private-Members

        private TimeSpan _CheckTimeout = TimeSpan.FromSeconds(15);
        private TimeSpan _DownloadTimeout = TimeSpan.FromMinutes(10);

        #endregion

        #region Public-Members

        /// <summary>The detected install. Required; defaults to an unknown install.</summary>
        public InstallInfo Install { get; set; } = new InstallInfo();

        /// <summary>The running version. Defaults to the product version.</summary>
        public string CurrentVersion { get; set; } = Mux.Core.Settings.Defaults.ProductVersion;

        /// <summary>
        /// The release base URL, or null to use <c>MUX_UPDATE_BASE_URL</c>, then the install record's, then
        /// <see cref="ReleaseFeed.DefaultBaseUrl"/>.
        /// </summary>
        public string? BaseUrl { get; set; } = null;

        /// <summary>The runtime identifier to install, or null to use the record's, then this machine's.</summary>
        public string? Rid { get; set; } = null;

        /// <summary>The key releases must be signed with. Defaults to <see cref="UpdateTrust.PublicKey"/>.</summary>
        public MinisignPublicKey TrustedKey { get; set; } = UpdateTrust.PublicKey;

        /// <summary>The HTTP handler, or null for a default one that follows redirects.</summary>
        public HttpMessageHandler? Handler { get; set; } = null;

        /// <summary>The longest an update check may take. Clamped to 1 second to 5 minutes. Defaults to 15 seconds.</summary>
        public TimeSpan CheckTimeout
        {
            get => _CheckTimeout;
            set => _CheckTimeout = Clamp(value, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(5));
        }

        /// <summary>The longest a whole download may take. Clamped to 5 seconds to 2 hours. Defaults to 10 minutes.</summary>
        public TimeSpan DownloadTimeout
        {
            get => _DownloadTimeout;
            set => _DownloadTimeout = Clamp(value, TimeSpan.FromSeconds(5), TimeSpan.FromHours(2));
        }

        /// <summary>Reads an environment variable. Defaults to the process environment.</summary>
        public Func<string, string?> GetEnvironment { get; set; } = Environment.GetEnvironmentVariable;

        #endregion

        #region Private-Methods

        private static TimeSpan Clamp(TimeSpan value, TimeSpan min, TimeSpan max)
        {
            if (value < min) return min;
            return value > max ? max : value;
        }

        #endregion
    }
}
