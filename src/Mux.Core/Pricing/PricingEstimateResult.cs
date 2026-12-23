namespace Mux.Core.Pricing
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The cost of a batch of usage records from <see cref="IPricingProvider.EstimateAsync"/>.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingEstimateResult
    {
        #region Private-Members

        private List<PricingEstimateItemResult> _Items = new List<PricingEstimateItemResult>();

        #endregion

        #region Public-Members

        /// <summary>The provider that priced the batch. May be empty.</summary>
        [JsonPropertyName("provider")]
        public string Provider { get; set; } = string.Empty;

        /// <summary>The batch's cost in US dollars (items that could not be priced are left out).</summary>
        [JsonPropertyName("totalUsd")]
        public decimal TotalUsd { get; set; }

        /// <summary>Each item's cost, in request order. Never null.</summary>
        [JsonPropertyName("items")]
        public List<PricingEstimateItemResult> Items
        {
            get => _Items;
            set => _Items = value ?? new List<PricingEstimateItemResult>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingEstimateResult"/> class.
        /// </summary>
        public PricingEstimateResult()
        {
        }

        #endregion
    }
}
