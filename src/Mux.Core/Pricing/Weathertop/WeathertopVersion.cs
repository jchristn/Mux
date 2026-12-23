namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One price version of a Weathertop rate card. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopVersion
    {
        #region Public-Members

        /// <summary>The first UTC day, or null when unknown.</summary>
        [JsonPropertyName("effective_from")]
        public string? EffectiveFrom { get; set; }

        /// <summary><c>current</c>, <c>superseded</c>, or <c>scheduled</c>.</summary>
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        /// <summary>How the start day is known: <c>published</c>, <c>observed</c>, <c>secondary</c>, or <c>unknown</c>.</summary>
        [JsonPropertyName("basis")]
        public string? Basis { get; set; }

        /// <summary>One price per usage bucket, or null.</summary>
        [JsonPropertyName("prices")]
        public List<WeathertopPriceComponent>? Prices { get; set; }

        /// <summary>Prices that differ for batch, a service tier, or a region, or null.</summary>
        [JsonPropertyName("variants")]
        public List<WeathertopVariant>? Variants { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopVersion"/> class.
        /// </summary>
        public WeathertopVersion()
        {
        }

        #endregion
    }
}
