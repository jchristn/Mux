namespace Mux.Core.Pricing.Weathertop
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// Why one estimate item could not be priced. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopItemError
    {
        #region Public-Members

        /// <summary>A stable code.</summary>
        [JsonPropertyName("code")]
        public string? Code { get; set; }

        /// <summary>Details.</summary>
        [JsonPropertyName("detail")]
        public string? Detail { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopItemError"/> class.
        /// </summary>
        public WeathertopItemError()
        {
        }

        #endregion
    }
}
