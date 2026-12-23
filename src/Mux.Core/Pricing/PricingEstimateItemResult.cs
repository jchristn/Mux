namespace Mux.Core.Pricing
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The cost of one <see cref="PricingEstimateItem"/>.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingEstimateItemResult
    {
        #region Private-Members

        private List<string> _Unpriced = new List<string>();
        private List<string> _Warnings = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>The item's own reference, or null.</summary>
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        /// <summary>The model id the provider matched, or null when the item could not be priced.</summary>
        [JsonPropertyName("matchedModel")]
        public string? MatchedModel { get; set; }

        /// <summary>The cost in US dollars, or null when the item could not be priced.</summary>
        [JsonPropertyName("totalUsd")]
        public decimal? TotalUsd { get; set; }

        /// <summary>Usage buckets the model has no price for. They are left out of <see cref="TotalUsd"/>, never priced at zero. Never null.</summary>
        [JsonPropertyName("unpriced")]
        public List<string> Unpriced
        {
            get => _Unpriced;
            set => _Unpriced = value ?? new List<string>();
        }

        /// <summary>Warnings, for example an id matched only by stripping its date. Never null.</summary>
        [JsonPropertyName("warnings")]
        public List<string> Warnings
        {
            get => _Warnings;
            set => _Warnings = value ?? new List<string>();
        }

        /// <summary>Why the item could not be priced, or null.</summary>
        [JsonPropertyName("error")]
        public string? Error { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingEstimateItemResult"/> class.
        /// </summary>
        public PricingEstimateItemResult()
        {
        }

        #endregion
    }
}
