namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One usage bucket's price on a Weathertop rate card. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopPriceComponent
    {
        #region Public-Members

        /// <summary>The usage bucket, for example <c>input_tokens</c>.</summary>
        [JsonPropertyName("dimension")]
        public string? Dimension { get; set; }

        /// <summary>What is counted, for example <c>tokens</c>.</summary>
        [JsonPropertyName("unit")]
        public string? Unit { get; set; }

        /// <summary>How many units the price covers, for example 1000000.</summary>
        [JsonPropertyName("per")]
        public long Per { get; set; }

        /// <summary>US dollars per <see cref="Per"/> units, as a decimal string.</summary>
        [JsonPropertyName("price")]
        public string? Price { get; set; }

        /// <summary>Long-context tiers, or null.</summary>
        [JsonPropertyName("tiers")]
        public List<WeathertopTier>? Tiers { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopPriceComponent"/> class.
        /// </summary>
        public WeathertopPriceComponent()
        {
        }

        #endregion
    }
}
