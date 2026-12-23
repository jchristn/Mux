namespace Mux.Core.Pricing
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Settings;

    /// <summary>
    /// The on-disk cache of pricing provider snapshots: <c>&lt;config&gt;/pricing-cache/&lt;provider&gt;.json</c> and its
    /// refresh status, <c>&lt;provider&gt;.status.json</c>. Writes are atomic, and an empty or invalid snapshot is refused,
    /// so the last good snapshot survives any failed or malformed refresh. A cache file that does not parse reads as no
    /// snapshot.
    /// <para>Thread safety: safe for concurrent use across threads and processes (each write is an atomic replace).</para>
    /// </summary>
    public sealed class PricingCache
    {
        #region Private-Members

        private static readonly Regex _SafeName = new Regex("^[a-z0-9][a-z0-9-]{0,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private readonly string _Directory;

        #endregion

        #region Public-Members

        /// <summary>The cache folder name inside the configuration directory.</summary>
        public const string FolderName = "pricing-cache";

        /// <summary>The cache folder. Never null.</summary>
        public string Directory => _Directory;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the cache to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PricingCache(string configDirectory)
        {
            if (String.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("The configuration directory is required.", nameof(configDirectory));
            _Directory = Path.Combine(configDirectory, FolderName);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The snapshot file of a provider.
        /// </summary>
        /// <param name="provider">The provider's registry name.</param>
        /// <returns>The path.</returns>
        /// <exception cref="ArgumentException">The name is not a valid registry name.</exception>
        public string SnapshotPath(string provider)
        {
            return Path.Combine(_Directory, Checked(provider) + ".json");
        }

        /// <summary>
        /// The status file of a provider.
        /// </summary>
        /// <param name="provider">The provider's registry name.</param>
        /// <returns>The path.</returns>
        /// <exception cref="ArgumentException">The name is not a valid registry name.</exception>
        public string StatusPath(string provider)
        {
            return Path.Combine(_Directory, Checked(provider) + ".status.json");
        }

        /// <summary>
        /// Read a provider's cached snapshot.
        /// </summary>
        /// <param name="provider">The provider's registry name.</param>
        /// <returns>The snapshot, or null when there is none, it does not parse, it is for another provider or format, or it is empty.</returns>
        /// <exception cref="ArgumentException">The name is not a valid registry name.</exception>
        public PricingSnapshot? Load(string provider)
        {
            string path = SnapshotPath(provider);
            try
            {
                PricingSnapshot? snapshot = ConfigJson.ReadFile<PricingSnapshot>(path);
                if (snapshot == null) return null;
                if (snapshot.Format != PricingSnapshot.CurrentFormat) return null;
                if (!String.Equals(snapshot.Provider, provider, StringComparison.OrdinalIgnoreCase)) return null;
                if (snapshot.Models.Count == 0) return null;
                return snapshot;
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Replace a provider's cached snapshot atomically.
        /// </summary>
        /// <param name="snapshot">The snapshot.</param>
        /// <param name="token">Cancellation token. Cancellation before the replace leaves the old snapshot.</param>
        /// <returns>A task that completes when the file is replaced.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
        /// <exception cref="PricingProviderException">The snapshot is empty or has an invalid provider name (code <c>malformed</c>); nothing is written.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(PricingSnapshot snapshot, CancellationToken token)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (snapshot.Models.Count == 0) throw new PricingProviderException("malformed", "Refusing to cache an empty pricing snapshot.");
            if (!_SafeName.IsMatch(snapshot.Provider ?? String.Empty)) throw new PricingProviderException("malformed", "Refusing to cache a snapshot for the provider '" + snapshot.Provider + "'.");
            snapshot.Format = PricingSnapshot.CurrentFormat;
            return AtomicFile.WriteAllTextAsync(SnapshotPath(snapshot.Provider ?? String.Empty), ConfigJson.Serialize(snapshot), token);
        }

        /// <summary>
        /// Read a provider's refresh status.
        /// </summary>
        /// <param name="provider">The provider's registry name.</param>
        /// <returns>The status; a new, empty one when there is none or it does not parse. Never null.</returns>
        /// <exception cref="ArgumentException">The name is not a valid registry name.</exception>
        public PricingRefreshStatus LoadStatus(string provider)
        {
            try
            {
                return ConfigJson.ReadFile<PricingRefreshStatus>(StatusPath(provider)) ?? new PricingRefreshStatus { Provider = provider };
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return new PricingRefreshStatus { Provider = provider };
            }
        }

        /// <summary>
        /// Replace a provider's refresh status atomically.
        /// </summary>
        /// <param name="status">The status.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is replaced.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="status"/> is null.</exception>
        /// <exception cref="ArgumentException">The status names an invalid provider.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveStatusAsync(PricingRefreshStatus status, CancellationToken token)
        {
            if (status == null) throw new ArgumentNullException(nameof(status));
            return AtomicFile.WriteAllTextAsync(StatusPath(status.Provider), ConfigJson.Serialize(status), token);
        }

        #endregion

        #region Private-Methods

        private static string Checked(string provider)
        {
            if (provider == null || !_SafeName.IsMatch(provider))
            {
                throw new ArgumentException("'" + provider + "' is not a pricing provider name (1 to 40 lowercase letters, digits, or dashes).", nameof(provider));
            }

            return provider;
        }

        #endregion
    }
}
