namespace Mux.Core.Pricing.Weathertop
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// A long-context tier: the whole request switches to this price once its input tokens exceed the threshold. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopTier
    {
        #region Public-Members

        /// <summary>The input-token threshold.</summary>
        [JsonPropertyName("above_input_tokens")]
        public long AboveInputTokens { get; set; }

        /// <summary>The tier's price as a decimal string.</summary>
        [JsonPropertyName("price")]
        public string? Price { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopTier"/> class.
        /// </summary>
        public WeathertopTier()
        {
        }

        #endregion
    }
}
