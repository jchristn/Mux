namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One usage record in a Weathertop estimate request. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopEstimateItemIn
    {
        #region Public-Members

        /// <summary>Your reference, echoed back.</summary>
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        /// <summary>The provider that billed the usage.</summary>
        [JsonPropertyName("provider")]
        public string Provider { get; set; } = string.Empty;

        /// <summary>The model id.</summary>
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        /// <summary>When the usage happened (UTC), or null for now.</summary>
        [JsonPropertyName("timestamp")]
        public string? Timestamp { get; set; }

        /// <summary>Disjoint usage buckets.</summary>
        [JsonPropertyName("usage")]
        public Dictionary<string, long> Usage { get; set; } = new Dictionary<string, long>();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopEstimateItemIn"/> class.
        /// </summary>
        public WeathertopEstimateItemIn()
        {
        }

        #endregion
    }
}
