namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The answer of <c>POST /v1/estimates</c>. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopEstimateResponse
    {
        #region Public-Members

        /// <summary>Each item's cost, in request order, or null.</summary>
        [JsonPropertyName("items")]
        public List<WeathertopEstimateItemOut>? Items { get; set; }

        /// <summary>The sum over items without an error, as a decimal string.</summary>
        [JsonPropertyName("total")]
        public string? Total { get; set; }

        /// <summary>How many items could not be priced.</summary>
        [JsonPropertyName("errors")]
        public int Errors { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopEstimateResponse"/> class.
        /// </summary>
        public WeathertopEstimateResponse()
        {
        }

        #endregion
    }
}
