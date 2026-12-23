namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Mux.Core.Models;
    using Mux.Core.Pricing;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;

    /// <summary>
    /// A throwaway configuration directory for pricing tests: <c>settings.json</c> with a chosen pricing source,
    /// <c>pricing.json</c> with chosen entries, and (optionally) the directory pushed as the active configuration so
    /// <see cref="SettingsLoader"/> reads it. Deleted on dispose.
    /// </summary>
    public sealed class PricingTestContext : IDisposable
    {
        #region Private-Members

        private readonly IDisposable? _Override;

        #endregion

        #region Public-Members

        /// <summary>The configuration directory.</summary>
        public string Directory { get; }

        /// <summary>A pricing service over <see cref="Directory"/> with the default registry.</summary>
        public PricingService Service => new PricingService(Directory);

        /// <summary>The snapshot cache of <see cref="Directory"/>.</summary>
        public PricingCache Cache => new PricingCache(Directory);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Create the directory.
        /// </summary>
        /// <param name="activate">Whether to push the directory as the active configuration directory.</param>
        public PricingTestContext(bool activate = true)
        {
            Directory = Path.Combine(Path.GetTempPath(), "mux-pricing-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(Directory);
            if (activate) _Override = SettingsLoader.PushConfigDirectoryOverride(Directory);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Write <c>settings.json</c> with the pricing settings changed by <paramref name="change"/>.
        /// </summary>
        /// <param name="change">Changes the pricing settings.</param>
        /// <returns>The saved pricing settings, as loaded back.</returns>
        public PricingSettings WriteSettings(Action<PricingSettings> change)
        {
            SettingsStore store = new SettingsStore(Directory);
            MuxSettings settings = store.LoadPersisted();
            change(settings.Pricing);
            store.Save(settings);
            return store.Load().Pricing;
        }

        /// <summary>
        /// Use Weathertop at <paramref name="baseUrl"/> with the given upstream providers (default anthropic, openai).
        /// </summary>
        /// <param name="baseUrl">The fake's URL.</param>
        /// <param name="providers">Upstream providers in preference order, or null for anthropic and openai.</param>
        /// <param name="autoRefresh">Whether stale snapshots refresh in the background. Default false, so tests decide when to fetch.</param>
        /// <returns>The saved settings.</returns>
        public PricingSettings UseWeathertop(string baseUrl, IEnumerable<string>? providers = null, bool autoRefresh = false)
        {
            return WriteSettings((PricingSettings p) =>
            {
                p.Source = WeathertopPricingProvider.ProviderName;
                p.AutoRefresh = autoRefresh;
                p.Weathertop.BaseUrl = baseUrl;
                p.Weathertop.Providers = new List<string>(providers ?? new[] { "anthropic", "openai" });
                p.Weathertop.TimeoutSeconds = 5;
                p.Weathertop.MaxRetryAfterSeconds = 2;
            });
        }

        /// <summary>
        /// Write <c>pricing.json</c> with exactly these entries.
        /// </summary>
        /// <param name="entries">Model id and price pairs.</param>
        public void WritePricingFile(Dictionary<string, ModelPricing> entries)
        {
            PricingTable table = new PricingTable { Version = "test" };
            foreach (KeyValuePair<string, ModelPricing> entry in entries)
            {
                table.Models[entry.Key] = entry.Value;
            }

            new PricingStore(Directory).Save(table);
        }

        /// <summary>
        /// Write <c>pricing.json</c> as seeded: every default entry, unchanged.
        /// </summary>
        public void WriteSeededDefaults()
        {
            new PricingStore(Directory).Save(DefaultPricing.Build());
        }

        /// <summary>Remove the directory and pop the override.</summary>
        public void Dispose()
        {
            _Override?.Dispose();
            try { System.IO.Directory.Delete(Directory, true); } catch (Exception) { }
        }

        #endregion
    }
}
