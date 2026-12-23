namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Telemetry;

    /// <summary>
    /// One model's price in a <see cref="PricingSnapshot"/>: the preferred price plus the price from every provider that
    /// lists the model, so the effective table can pick the one matching an endpoint's adapter.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingSnapshotEntry
    {
        #region Private-Members

        private string _Model = String.Empty;
        private string _Provider = String.Empty;
        private ModelPricing _Pricing = new ModelPricing();
        private Dictionary<string, ModelPricing> _ByProvider = new Dictionary<string, ModelPricing>(StringComparer.OrdinalIgnoreCase);
        private List<string> _Notes = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>The model id, as the provider's API names it. Never null.</summary>
        [JsonPropertyName("model")]
        public string Model
        {
            get => _Model;
            set => _Model = value ?? String.Empty;
        }

        /// <summary>The provider whose price is <see cref="Pricing"/> (the first in preference order). Never null.</summary>
        [JsonPropertyName("provider")]
        public string Provider
        {
            get => _Provider;
            set => _Provider = value ?? String.Empty;
        }

        /// <summary>The preferred price in US dollars per million tokens. Never null.</summary>
        [JsonPropertyName("pricing")]
        public ModelPricing Pricing
        {
            get => _Pricing;
            set => _Pricing = value ?? new ModelPricing();
        }

        /// <summary>The price from each provider that lists the model, keyed case-insensitively by provider. Never null.</summary>
        [JsonPropertyName("byProvider")]
        public Dictionary<string, ModelPricing> ByProvider
        {
            get => _ByProvider;
            set => _ByProvider = value == null
                ? new Dictionary<string, ModelPricing>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, ModelPricing>(value, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Where the preferred price was read, or null when unknown.</summary>
        [JsonPropertyName("sourceUrl")]
        public string? SourceUrl { get; set; }

        /// <summary>The first UTC day the preferred price applies, or null when unknown.</summary>
        [JsonPropertyName("effectiveFrom")]
        public string? EffectiveFrom { get; set; }

        /// <summary>What the price fields cannot express (long-context tiers, variants, provider notes). Never null.</summary>
        [JsonPropertyName("notes")]
        public List<string> Notes
        {
            get => _Notes;
            set => _Notes = value ?? new List<string>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingSnapshotEntry"/> class.
        /// </summary>
        public PricingSnapshotEntry()
        {
        }

        #endregion
    }
}
