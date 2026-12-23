namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Builds the <see cref="PricingTable"/> every caller prices usage with (the agent loop, usage analytics, the sidebar,
    /// the dashboard) from the configured pricing source. It reads only local files, never the network, so cost stays
    /// synchronous and works offline.
    /// <list type="bullet">
    /// <item><description>Source <c>file</c> (the default): <c>pricing.json</c> as it is, exactly as before.</description></item>
    /// <item><description>A provider source with a cached snapshot: the curated defaults, then the provider's prices, then the
    /// user's <c>pricing.json</c> overrides on top (or under the provider's prices when
    /// <see cref="PricingSettings.OverridesWin"/> is false). For a model several upstream providers price, the one matching the
    /// endpoint's adapter wins, then the snapshot's preference order.</description></item>
    /// <item><description>A provider source with no snapshot yet, or an unknown provider: <c>pricing.json</c>, with a notice.</description></item>
    /// </list>
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class EffectivePricingService
    {
        #region Public-Methods

        /// <summary>
        /// Build the effective pricing.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="settings">The pricing settings.</param>
        /// <param name="preferredUpstream">The upstream provider of the endpoint being priced (see <see cref="PricingAdapterMap"/>), or null.</param>
        /// <param name="registry">The provider registry, or null for <see cref="PricingProviderRegistry.Default"/>.</param>
        /// <returns>The effective pricing. Never null.</returns>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        public static EffectivePricing Build(string configDirectory, PricingSettings settings, string? preferredUpstream = null, PricingProviderRegistry? registry = null)
        {
            if (String.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("The configuration directory is required.", nameof(configDirectory));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            PricingProviderRegistry providers = registry ?? PricingProviderRegistry.Default;
            PricingTable file = new PricingStore(configDirectory).Load();
            EffectivePricing result = new EffectivePricing { Source = settings.Source };

            if (settings.Source == PricingSettings.FileSource)
            {
                FromFile(result, file);
                return result;
            }

            IPricingProvider? provider = providers.Find(settings.Source);
            if (provider == null)
            {
                FromFile(result, file);
                result.UsingFallback = true;
                result.Notices.Add("No pricing provider is named '" + settings.Source + "'; prices come from " + PricingStore.FileName + ". Known: " + String.Join(", ", providers.Names) + ".");
                return result;
            }

            PricingSnapshot? snapshot = new PricingCache(configDirectory).Load(provider.Name);
            if (snapshot == null)
            {
                FromFile(result, file);
                result.UsingFallback = true;
                result.Notices.Add("No prices from " + provider.DisplayName + " yet; " + PricingStore.FileName + " applies until the first refresh succeeds.");
                return result;
            }

            result.Snapshot = snapshot;
            Merge(result, file, snapshot, settings.OverridesWin, preferredUpstream);
            result.Table.Version = provider.Name + " " + snapshot.FetchedUtc.ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture);
            if (snapshot.FallbackProviders.Count > 0)
            {
                result.Notices.Add("Prices for " + String.Join(", ", snapshot.FallbackProviders) + " come from a third-party fallback dataset because the official page could not be read.");
            }

            return result;
        }

        /// <summary>
        /// Build the effective pricing for the active configuration directory and settings.
        /// </summary>
        /// <param name="preferredUpstream">The upstream provider of the endpoint being priced, or null.</param>
        /// <returns>The effective pricing. Never null.</returns>
        public static EffectivePricing Build(string? preferredUpstream = null)
        {
            string directory = SettingsLoader.GetConfigDirectory();
            return Build(directory, LoadSettings(directory), preferredUpstream);
        }

        /// <summary>
        /// Read the pricing settings of a configuration directory, falling back to the defaults when <c>settings.json</c>
        /// does not parse, so a broken settings file never breaks cost.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <returns>The pricing settings. Never null.</returns>
        public static PricingSettings LoadSettings(string configDirectory)
        {
            try
            {
                return new SettingsStore(configDirectory).Load().Pricing;
            }
            catch (Exception ex) when (ex is ConfigFileJsonException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                return new PricingSettings();
            }
        }

        #endregion

        #region Private-Methods

        private static void FromFile(EffectivePricing result, PricingTable file)
        {
            result.Table = new PricingTable { Version = file.Version };
            foreach (KeyValuePair<string, ModelPricing> entry in file.Models)
            {
                if (entry.Value == null) continue;
                result.Table.Models[entry.Key] = entry.Value;
                result.Sources[entry.Key] = PricingOverrideClassifier.IsOverride(entry.Key, entry.Value) ? PricingEntrySourceEnum.File : PricingEntrySourceEnum.Default;
            }
        }

        private static void Merge(EffectivePricing result, PricingTable file, PricingSnapshot snapshot, bool overridesWin, string? preferredUpstream)
        {
            PricingTable table = new PricingTable();
            List<KeyValuePair<string, ModelPricing>> overrides = new List<KeyValuePair<string, ModelPricing>>();
            foreach (KeyValuePair<string, ModelPricing> entry in file.Models)
            {
                if (entry.Value == null) continue;
                if (PricingOverrideClassifier.IsOverride(entry.Key, entry.Value))
                {
                    overrides.Add(entry);
                    continue;
                }

                table.Models[entry.Key] = entry.Value;
                result.Sources[entry.Key] = PricingEntrySourceEnum.Default;
            }

            if (!overridesWin) ApplyOverrides(result, table, overrides);

            foreach (KeyValuePair<string, PricingSnapshotEntry> entry in snapshot.Models)
            {
                if (entry.Value == null) continue;
                ModelPricing pricing = entry.Value.Pricing;
                string upstream = entry.Value.Provider;
                if (!String.IsNullOrWhiteSpace(preferredUpstream)
                    && entry.Value.ByProvider.TryGetValue(preferredUpstream, out ModelPricing? preferred)
                    && preferred != null)
                {
                    pricing = preferred;
                    upstream = preferredUpstream;
                }

                table.Models[entry.Key] = pricing;
                result.Sources[entry.Key] = PricingEntrySourceEnum.Provider;
                if (!String.IsNullOrWhiteSpace(upstream)) result.Upstreams[entry.Key] = upstream;
            }

            if (overridesWin) ApplyOverrides(result, table, overrides);
            result.Table = table;
        }

        private static void ApplyOverrides(EffectivePricing result, PricingTable table, List<KeyValuePair<string, ModelPricing>> overrides)
        {
            foreach (KeyValuePair<string, ModelPricing> entry in overrides)
            {
                table.Models[entry.Key] = entry.Value;
                result.Sources[entry.Key] = PricingEntrySourceEnum.Override;
                result.Upstreams.Remove(entry.Key);
            }
        }

        #endregion
    }
}
