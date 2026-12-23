namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The answer of <c>GET /v1/rates</c>: the rate cards in effect on a day. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopRateCardList
    {
        #region Public-Members

        /// <summary>The UTC day the rates are for.</summary>
        [JsonPropertyName("as_of")]
        public string? AsOf { get; set; }

        /// <summary>The rate cards; null when the answer had none.</summary>
        [JsonPropertyName("rates")]
        public List<WeathertopRateCard>? Rates { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopRateCardList"/> class.
        /// </summary>
        public WeathertopRateCardList()
        {
        }

        #endregion
    }
}
