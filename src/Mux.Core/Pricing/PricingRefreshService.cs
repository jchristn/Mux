namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Concurrent;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;

    /// <summary>
    /// Fetches a pricing provider's prices and caches them: on demand (<see cref="RefreshAsync"/>, behind
    /// <c>mux pricing refresh</c> and every Refresh action) and in the background when the cached snapshot is stale
    /// (<see cref="TriggerIfStale"/>, called whenever pricing is read). A run never waits for a refresh. A failed refresh
    /// keeps the last good snapshot and records why; after a failure the background refresh waits
    /// <see cref="RetryBackoff"/> before trying again, so an offline machine does not hammer the service.
    /// <para>Thread safety: safe for concurrent use; refreshes of the same directory and provider are serialized.</para>
    /// </summary>
    public static class PricingRefreshService
    {
        #region Private-Members

        private static readonly ConcurrentDictionary<string, SemaphoreSlim> _Gates = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, byte> _InFlight = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
        private static long _BackgroundStarts = 0;

        #endregion

        #region Public-Members

        /// <summary>
        /// Raised after every refresh attempt that fetched (successful or not), on the refreshing thread. Handlers must
        /// not throw or block; the local server turns it into a <c>pricing_refreshed</c> WebSocket frame.
        /// </summary>
        public static event EventHandler<PricingRefreshedEventArgs>? Refreshed;

        /// <summary>The longest wait after a failed attempt before the background refresh tries again (15 minutes, or the refresh interval when shorter).</summary>
        public static readonly TimeSpan RetryBackoff = TimeSpan.FromMinutes(15);

        /// <summary>How many background refreshes this process has started; for diagnostics and tests.</summary>
        public static long BackgroundStarts => Interlocked.Read(ref _BackgroundStarts);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Fetch the configured provider's prices now and cache them.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="settings">The pricing settings.</param>
        /// <param name="registry">The provider registry, or null for <see cref="PricingProviderRegistry.Default"/>.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The outcome; failures are reported in it, not thrown. Never null.</returns>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public static async Task<PricingRefreshResult> RefreshAsync(string configDirectory, PricingSettings settings, PricingProviderRegistry? registry, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("The configuration directory is required.", nameof(configDirectory));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            PricingProviderRegistry providers = registry ?? PricingProviderRegistry.Default;
            PricingRefreshResult result = new PricingRefreshResult { Source = settings.Source };
            IPricingProvider? provider = providers.Find(settings.Source);
            if (provider == null)
            {
                result.ErrorCode = "unknown_source";
                result.Message = "No pricing provider is named '" + settings.Source + "'. Known: " + String.Join(", ", providers.Names) + ".";
                return result;
            }

            if (!provider.IsRemote)
            {
                result.Skipped = true;
                result.Success = true;
                result.Message = provider.DisplayName + " is read directly; there is nothing to refresh.";
                return result;
            }

            SemaphoreSlim gate = _Gates.GetOrAdd(Key(configDirectory, provider.Name), (string _) => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await FetchAndCacheAsync(configDirectory, settings, provider, result, token).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>
        /// Whether a snapshot should be refreshed: there is none, or it is older than the refresh interval.
        /// </summary>
        /// <param name="settings">The pricing settings.</param>
        /// <param name="snapshot">The cached snapshot, or null.</param>
        /// <param name="nowUtc">The current time.</param>
        /// <returns>True when stale.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        public static bool IsStale(PricingSettings settings, PricingSnapshot? snapshot, DateTime nowUtc)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (snapshot == null) return true;
            return nowUtc - snapshot.FetchedUtc >= TimeSpan.FromHours(settings.RefreshHours);
        }

        /// <summary>
        /// Whether a failed attempt is recent enough that the background refresh should wait.
        /// </summary>
        /// <param name="settings">The pricing settings.</param>
        /// <param name="status">The provider's refresh status.</param>
        /// <param name="nowUtc">The current time.</param>
        /// <returns>True while backing off.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static bool IsBackingOff(PricingSettings settings, PricingRefreshStatus status, DateTime nowUtc)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (status == null) throw new ArgumentNullException(nameof(status));
            if (status.LastAttemptUtc == null || status.LastError == null) return false;
            TimeSpan interval = TimeSpan.FromHours(settings.RefreshHours);
            TimeSpan backoff = interval < RetryBackoff ? interval : RetryBackoff;
            return nowUtc - status.LastAttemptUtc.Value < backoff;
        }

        /// <summary>
        /// Start a background refresh when the source is a remote provider, automatic refresh is on, the snapshot is stale,
        /// no refresh is running for it in this process, and the last failure is not too recent. Returns at once; the
        /// refresh never blocks the caller and its failures are only recorded.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="settings">The pricing settings.</param>
        /// <param name="registry">The provider registry, or null for <see cref="PricingProviderRegistry.Default"/>.</param>
        /// <returns>True when a refresh was started.</returns>
        public static bool TriggerIfStale(string configDirectory, PricingSettings settings, PricingProviderRegistry? registry = null)
        {
            if (String.IsNullOrWhiteSpace(configDirectory) || settings == null) return false;
            if (!settings.AutoRefresh || settings.Source == PricingSettings.FileSource) return false;
            PricingProviderRegistry providers = registry ?? PricingProviderRegistry.Default;
            IPricingProvider? provider = providers.Find(settings.Source);
            if (provider == null || !provider.IsRemote) return false;
            try
            {
                PricingCache cache = new PricingCache(configDirectory);
                DateTime now = DateTime.UtcNow;
                if (!IsStale(settings, cache.Load(provider.Name), now)) return false;
                if (IsBackingOff(settings, cache.LoadStatus(provider.Name), now)) return false;
            }
            catch (ArgumentException)
            {
                return false;
            }

            string key = Key(configDirectory, provider.Name);
            if (!_InFlight.TryAdd(key, 0)) return false;
            Interlocked.Increment(ref _BackgroundStarts);
            _ = Task.Run(async () =>
            {
                try
                {
                    await RefreshAsync(configDirectory, settings, providers, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // A background refresh must never surface; its outcome is already in the status file.
                }
                finally
                {
                    _InFlight.TryRemove(key, out byte _);
                }
            });
            return true;
        }

        /// <summary>
        /// Whether a background refresh is running for a directory's provider in this process.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="provider">The provider's registry name.</param>
        /// <returns>True while one runs.</returns>
        public static bool IsRefreshing(string configDirectory, string provider)
        {
            return _InFlight.ContainsKey(Key(configDirectory ?? String.Empty, provider ?? String.Empty));
        }

        #endregion

        #region Private-Methods

        private static string Key(string configDirectory, string provider)
        {
            return Path.GetFullPath(configDirectory) + "|" + provider;
        }

        private static async Task<PricingRefreshResult> FetchAndCacheAsync(string configDirectory, PricingSettings settings, IPricingProvider provider, PricingRefreshResult result, CancellationToken token)
        {
            PricingCache cache = new PricingCache(configDirectory);
            PricingRefreshStatus status = cache.LoadStatus(provider.Name);
            status.Provider = provider.Name;
            status.LastAttemptUtc = DateTime.UtcNow;
            try
            {
                PricingSnapshot snapshot = await provider.FetchAsync(new PricingFetchRequest(settings, configDirectory), token).ConfigureAwait(false);
                snapshot.Provider = provider.Name;
                await cache.SaveAsync(snapshot, token).ConfigureAwait(false);
                status.LastSuccessUtc = snapshot.FetchedUtc;
                status.LastError = null;
                status.LastErrorCode = null;
                result.Success = true;
                result.ModelCount = snapshot.Models.Count;
                result.FetchedUtc = snapshot.FetchedUtc;
                result.Warnings = snapshot.Warnings;
                result.FallbackProviders = snapshot.FallbackProviders;
                result.Message = provider.DisplayName + ": " + snapshot.Models.Count + " model prices cached.";
            }
            catch (PricingProviderException ex)
            {
                Fail(status, result, ex.Code, provider.DisplayName + ": " + ex.Message);
            }
            catch (IOException ex)
            {
                Fail(status, result, "io", provider.DisplayName + ": the cache could not be written: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Fail(status, result, "io", provider.DisplayName + ": the cache could not be written: " + ex.Message);
            }

            try
            {
                await cache.SaveStatusAsync(status, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // The status is advisory; the snapshot (or its absence) is what pricing reads.
            }

            Raise(configDirectory, result);
            return result;
        }

        private static void Fail(PricingRefreshStatus status, PricingRefreshResult result, string code, string message)
        {
            status.LastError = message;
            status.LastErrorCode = code;
            result.Success = false;
            result.ErrorCode = code;
            result.Message = message;
        }

        private static void Raise(string configDirectory, PricingRefreshResult result)
        {
            EventHandler<PricingRefreshedEventArgs>? handler = Refreshed;
            if (handler == null) return;
            foreach (Delegate subscriber in handler.GetInvocationList())
            {
                try
                {
                    ((EventHandler<PricingRefreshedEventArgs>)subscriber)(null, new PricingRefreshedEventArgs(configDirectory, result));
                }
                catch (Exception)
                {
                    // A subscriber must never break a refresh.
                }
            }
        }

        #endregion
    }
}
