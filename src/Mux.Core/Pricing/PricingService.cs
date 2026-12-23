namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;

    /// <summary>
    /// What every surface (the CLI verb, the terminal's <c>/pricing</c>, the REST routes, the desktop app, and through
    /// them the dashboard, VS Code, and Mux Cloud) does with pricing sources: read the status, list providers, switch the
    /// source, refresh, explain one model's price, and price usage exactly. One implementation, so every caller sees the
    /// same behavior.
    /// <para>Thread safety: safe for concurrent use.</para>
    /// </summary>
    public sealed class PricingService
    {
        #region Private-Members

        private readonly string _ConfigDirectory;
        private readonly PricingProviderRegistry _Registry;

        #endregion

        #region Public-Members

        /// <summary>The configuration directory. Never null.</summary>
        public string ConfigDirectory => _ConfigDirectory;

        /// <summary>The provider registry. Never null.</summary>
        public PricingProviderRegistry Registry => _Registry;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the service to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory, or null for the active one.</param>
        /// <param name="registry">The provider registry, or null for <see cref="PricingProviderRegistry.Default"/>.</param>
        public PricingService(string? configDirectory = null, PricingProviderRegistry? registry = null)
        {
            _ConfigDirectory = String.IsNullOrWhiteSpace(configDirectory) ? SettingsLoader.GetConfigDirectory() : configDirectory;
            _Registry = registry ?? PricingProviderRegistry.Default;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The pricing settings in effect.
        /// </summary>
        /// <returns>The settings. Never null.</returns>
        public PricingSettings LoadSettings()
        {
            return EffectivePricingService.LoadSettings(_ConfigDirectory);
        }

        /// <summary>
        /// The effective pricing.
        /// </summary>
        /// <param name="preferredUpstream">The upstream provider of the endpoint being priced, or null.</param>
        /// <returns>The effective pricing. Never null.</returns>
        public EffectivePricing Effective(string? preferredUpstream = null)
        {
            return EffectivePricingService.Build(_ConfigDirectory, LoadSettings(), preferredUpstream, _Registry);
        }

        /// <summary>
        /// The state of the configured source.
        /// </summary>
        /// <returns>The status. Never null.</returns>
        public PricingSourceStatus GetStatus()
        {
            PricingSettings settings = LoadSettings();
            EffectivePricing effective = EffectivePricingService.Build(_ConfigDirectory, settings, null, _Registry);
            IPricingProvider? provider = _Registry.Find(settings.Source);
            PricingSourceStatus status = new PricingSourceStatus
            {
                Source = settings.Source,
                DisplayName = provider?.DisplayName ?? settings.Source,
                Known = provider != null,
                Remote = provider?.IsRemote ?? false,
                UsingFallback = effective.UsingFallback,
                ModelCount = effective.Table.Models.Count,
                OverrideCount = new PricingStore(_ConfigDirectory).Load().Models.Count(e => PricingOverrideClassifier.IsOverride(e.Key, e.Value)),
                RefreshHours = settings.RefreshHours,
                OverridesWin = settings.OverridesWin,
                AutoRefresh = settings.AutoRefresh,
                Notices = effective.Notices
            };

            if (provider == null || !provider.IsRemote)
            {
                status.SourceUrl = provider == null ? null : PricingStore.FileName;
                return status;
            }

            if (provider.Name == WeathertopPricingProvider.ProviderName)
            {
                status.Providers = new List<string>(settings.Weathertop.Providers);
            }

            PricingCache cache = new PricingCache(_ConfigDirectory);
            PricingRefreshStatus refresh = cache.LoadStatus(provider.Name);
            PricingSnapshot? snapshot = effective.Snapshot ?? cache.Load(provider.Name);
            DateTime now = DateTime.UtcNow;
            status.LastAttemptUtc = refresh.LastAttemptUtc;
            status.LastSuccessUtc = refresh.LastSuccessUtc;
            status.LastError = refresh.LastError;
            status.LastErrorCode = refresh.LastErrorCode;
            status.Stale = PricingRefreshService.IsStale(settings, snapshot, now);
            status.Refreshing = PricingRefreshService.IsRefreshing(_ConfigDirectory, provider.Name);
            status.SourceUrl = snapshot?.SourceUrl ?? (provider.Name == WeathertopPricingProvider.ProviderName ? settings.Weathertop.BaseUrl : null);
            if (snapshot != null)
            {
                status.ProviderModelCount = snapshot.Models.Count;
                status.FetchedUtc = snapshot.FetchedUtc;
                status.AgeHours = Math.Round(Math.Max(0, (now - snapshot.FetchedUtc).TotalHours), 2);
                status.FallbackProviders = new List<string>(snapshot.FallbackProviders);
                status.Warnings = new List<string>(snapshot.Warnings);
            }

            return status;
        }

        /// <summary>
        /// Every registered provider, the configured one marked active.
        /// </summary>
        /// <returns>The providers, in registration order. Never null.</returns>
        public List<PricingProviderSummary> ListProviders()
        {
            string active = LoadSettings().Source;
            return _Registry.Providers.Select(p => PricingProviderSummary.From(p, String.Equals(p.Name, active, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        /// <summary>
        /// Switch the pricing source in <c>settings.json</c> (other settings are untouched), optionally refreshing the new
        /// source at once.
        /// </summary>
        /// <param name="source">The provider's registry name.</param>
        /// <param name="refresh">Whether to refresh a remote source right after switching.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The refresh outcome when <paramref name="refresh"/> is true and the source is remote; otherwise null.</returns>
        /// <exception cref="PricingProviderException">No provider is registered under <paramref name="source"/> (code <c>unknown_source</c>); nothing is saved.</exception>
        /// <exception cref="ConfigFileJsonException"><c>settings.json</c> does not parse; it is left untouched.</exception>
        /// <exception cref="System.IO.IOException">The settings file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<PricingRefreshResult?> SetSourceAsync(string source, bool refresh, CancellationToken token)
        {
            IPricingProvider provider = _Registry.Get(source);
            SettingsStore store = new SettingsStore(_ConfigDirectory);
            MuxSettings settings = store.LoadPersisted();
            settings.Pricing.Source = provider.Name;
            await store.SaveAsync(settings, token).ConfigureAwait(false);
            if (!refresh || !provider.IsRemote) return null;
            return await RefreshAsync(token).ConfigureAwait(false);
        }

        /// <summary>
        /// Refresh the configured source now.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The outcome; failures are reported in it. Never null.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<PricingRefreshResult> RefreshAsync(CancellationToken token)
        {
            return PricingRefreshService.RefreshAsync(_ConfigDirectory, LoadSettings(), _Registry, token);
        }

        /// <summary>
        /// Explain one model's effective price.
        /// </summary>
        /// <param name="model">The model id.</param>
        /// <param name="preferredUpstream">The upstream provider of the endpoint, or null.</param>
        /// <returns>The model's price and origin; <see cref="PricingModelInfo.Pricing"/> is null when unpriced. Never null.</returns>
        /// <exception cref="ArgumentException"><paramref name="model"/> is blank.</exception>
        public PricingModelInfo Describe(string model, string? preferredUpstream = null)
        {
            if (String.IsNullOrWhiteSpace(model)) throw new ArgumentException("A model id is required.", nameof(model));
            EffectivePricing effective = Effective(preferredUpstream);
            PricingModelInfo info = new PricingModelInfo { Model = model.Trim() };
            if (!effective.Table.TryResolveKey(model, out string key)) return info;
            info.MatchedModel = key;
            info.Pricing = effective.Table.Models[key];
            info.Origin = effective.Sources.TryGetValue(key, out PricingEntrySourceEnum origin) ? OriginName(origin) : OriginName(PricingEntrySourceEnum.File);
            if (effective.Upstreams.TryGetValue(key, out string? upstream)) info.Upstream = upstream;
            if (effective.Snapshot != null && effective.Snapshot.Models.TryGetValue(key, out PricingSnapshotEntry? entry) && entry != null)
            {
                info.ByProvider = new Dictionary<string, ModelPricing>(entry.ByProvider, StringComparer.OrdinalIgnoreCase);
                if (info.Origin == OriginName(PricingEntrySourceEnum.Provider))
                {
                    info.SourceUrl = entry.SourceUrl;
                    info.Notes = new List<string>(entry.Notes);
                }
            }

            return info;
        }

        /// <summary>
        /// Every model of the effective table with its price and origin, sorted by model id.
        /// </summary>
        /// <returns>The models. Never null.</returns>
        public List<PricingModelInfo> DescribeAll()
        {
            EffectivePricing effective = Effective();
            List<PricingModelInfo> items = new List<PricingModelInfo>();
            foreach (KeyValuePair<string, ModelPricing> entry in effective.Table.Models.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            {
                PricingModelInfo info = new PricingModelInfo { Model = entry.Key, MatchedModel = entry.Key, Pricing = entry.Value };
                info.Origin = effective.Sources.TryGetValue(entry.Key, out PricingEntrySourceEnum origin) ? OriginName(origin) : OriginName(PricingEntrySourceEnum.File);
                if (effective.Upstreams.TryGetValue(entry.Key, out string? upstream)) info.Upstream = upstream;
                items.Add(info);
            }

            return items;
        }

        /// <summary>
        /// Price usage exactly with the configured source.
        /// </summary>
        /// <param name="items">The usage to price.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The cost. Never null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
        /// <exception cref="PricingProviderException">The source is unknown, or the estimate failed.</exception>
        /// <exception cref="NotSupportedException">The source cannot price usage exactly.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<PricingEstimateResult> EstimateAsync(IReadOnlyList<PricingEstimateItem> items, CancellationToken token)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            PricingSettings settings = LoadSettings();
            IPricingProvider provider = _Registry.Get(settings.Source);
            if (!provider.SupportsEstimates)
            {
                throw new NotSupportedException("The pricing source '" + provider.Name + "' cannot price usage exactly; switch to one that can, such as weathertop.");
            }

            return provider.EstimateAsync(new PricingFetchRequest(settings, _ConfigDirectory), items, token);
        }

        /// <summary>
        /// The wire name of an entry source.
        /// </summary>
        /// <param name="source">The source.</param>
        /// <returns><c>default</c>, <c>file</c>, <c>override</c>, or <c>provider</c>.</returns>
        public static string OriginName(PricingEntrySourceEnum source)
        {
            switch (source)
            {
                case PricingEntrySourceEnum.Default: return "default";
                case PricingEntrySourceEnum.Override: return "override";
                case PricingEntrySourceEnum.Provider: return "provider";
                default: return "file";
            }
        }

        #endregion
    }
}
