namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Telemetry;

    /// <summary>
    /// The pricing table every caller prices usage with, plus where each model's price came from: the active provider's
    /// cached snapshot, the user's <c>pricing.json</c> overrides, and the curated defaults, merged by
    /// <see cref="EffectivePricingService"/>.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class EffectivePricing
    {
        #region Private-Members

        private PricingTable _Table = new PricingTable();
        private Dictionary<string, PricingEntrySourceEnum> _Sources = new Dictionary<string, PricingEntrySourceEnum>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string> _Upstreams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private List<string> _Notices = new List<string>();
        private string _Source = Mux.Core.Models.PricingSettings.FileSource;

        #endregion

        #region Public-Members

        /// <summary>The merged table. Never null.</summary>
        public PricingTable Table
        {
            get => _Table;
            set => _Table = value ?? new PricingTable();
        }

        /// <summary>Where each model's price came from, keyed case-insensitively by model id. Never null.</summary>
        public Dictionary<string, PricingEntrySourceEnum> Sources
        {
            get => _Sources;
            set => _Sources = value ?? new Dictionary<string, PricingEntrySourceEnum>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>For provider prices, the upstream provider whose rate was used (for example <c>anthropic</c>). Never null.</summary>
        public Dictionary<string, string> Upstreams
        {
            get => _Upstreams;
            set => _Upstreams = value ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The configured source name. Never null.</summary>
        public string Source
        {
            get => _Source;
            set => _Source = value ?? Mux.Core.Models.PricingSettings.FileSource;
        }

        /// <summary>The snapshot the table was built from, or null when the source is <c>file</c> or no snapshot exists yet.</summary>
        public PricingSnapshot? Snapshot { get; set; }

        /// <summary>True when a provider source is configured but its prices are not in use (unknown provider or no snapshot yet), so <c>pricing.json</c> applies.</summary>
        public bool UsingFallback { get; set; }

        /// <summary>Things a user should know, for example that no snapshot exists yet. Never null.</summary>
        public List<string> Notices
        {
            get => _Notices;
            set => _Notices = value ?? new List<string>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="EffectivePricing"/> class.
        /// </summary>
        public EffectivePricing()
        {
        }

        #endregion
    }
}
