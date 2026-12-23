namespace Mux.Core.Pricing
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Telemetry;

    /// <summary>
    /// One model's effective price and where it came from (<c>mux pricing show &lt;model&gt;</c>).
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingModelInfo
    {
        #region Private-Members

        private List<string> _Notes = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>The model id as asked. Never null.</summary>
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        /// <summary>The table key that matched (it differs when a dated id matched its base model), or null when unpriced.</summary>
        [JsonPropertyName("matchedModel")]
        public string? MatchedModel { get; set; }

        /// <summary>The price per million tokens, or null when the model is unpriced (it then costs nothing in usage figures).</summary>
        [JsonPropertyName("pricing")]
        public ModelPricing? Pricing { get; set; }

        /// <summary>Where the price came from: <c>default</c>, <c>file</c>, <c>override</c>, or <c>provider</c>; null when unpriced.</summary>
        [JsonPropertyName("origin")]
        public string? Origin { get; set; }

        /// <summary>For provider prices, the upstream provider whose rate applies; otherwise null.</summary>
        [JsonPropertyName("upstream")]
        public string? Upstream { get; set; }

        /// <summary>Where a provider price was read, or null.</summary>
        [JsonPropertyName("sourceUrl")]
        public string? SourceUrl { get; set; }

        /// <summary>The prices every upstream provider lists for the model (provider sources only). Never null.</summary>
        [JsonPropertyName("byProvider")]
        public Dictionary<string, ModelPricing> ByProvider { get; set; } = new Dictionary<string, ModelPricing>();

        /// <summary>What the price cannot express (tiers, variants, provider notes). Never null.</summary>
        [JsonPropertyName("notes")]
        public List<string> Notes
        {
            get => _Notes;
            set => _Notes = value ?? new List<string>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingModelInfo"/> class.
        /// </summary>
        public PricingModelInfo()
        {
        }

        #endregion
    }
}
