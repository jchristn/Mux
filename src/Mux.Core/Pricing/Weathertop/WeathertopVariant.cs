namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Prices that apply under request conditions such as batch processing. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopVariant
    {
        #region Public-Members

        /// <summary>The request conditions, for example <c>processing: batch</c>.</summary>
        [JsonPropertyName("when")]
        public Dictionary<string, string>? When { get; set; }

        /// <summary>Only the prices that differ from the standard ones.</summary>
        [JsonPropertyName("prices")]
        public List<WeathertopPriceComponent>? Prices { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopVariant"/> class.
        /// </summary>
        public WeathertopVariant()
        {
        }

        #endregion
    }
}
