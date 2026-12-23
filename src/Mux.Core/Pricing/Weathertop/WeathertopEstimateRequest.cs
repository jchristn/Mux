namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The body of <c>POST /v1/estimates</c>. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopEstimateRequest
    {
        #region Public-Members

        /// <summary>The usage records to price.</summary>
        [JsonPropertyName("items")]
        public List<WeathertopEstimateItemIn> Items { get; set; } = new List<WeathertopEstimateItemIn>();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopEstimateRequest"/> class.
        /// </summary>
        public WeathertopEstimateRequest()
        {
        }

        #endregion
    }
}
