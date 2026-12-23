namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One item's cost in a Weathertop estimate answer. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopEstimateItemOut
    {
        #region Public-Members

        /// <summary>The item's reference, or null.</summary>
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        /// <summary>The model id matched, or null.</summary>
        [JsonPropertyName("matched_model")]
        public string? MatchedModel { get; set; }

        /// <summary>The item's cost as a decimal string, or null.</summary>
        [JsonPropertyName("total")]
        public string? Total { get; set; }

        /// <summary>Buckets with usage but no price, or null.</summary>
        [JsonPropertyName("unpriced")]
        public List<string>? Unpriced { get; set; }

        /// <summary>Warnings, or null.</summary>
        [JsonPropertyName("warnings")]
        public List<string>? Warnings { get; set; }

        /// <summary>Why the item could not be priced, or null.</summary>
        [JsonPropertyName("error")]
        public WeathertopItemError? Error { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopEstimateItemOut"/> class.
        /// </summary>
        public WeathertopEstimateItemOut()
        {
        }

        #endregion
    }
}
