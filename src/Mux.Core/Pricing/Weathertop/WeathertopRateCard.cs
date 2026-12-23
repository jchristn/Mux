namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One model's rate card from Weathertop. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopRateCard
    {
        #region Public-Members

        /// <summary>The provider id, for example <c>anthropic</c>.</summary>
        [JsonPropertyName("provider")]
        public string? Provider { get; set; }

        /// <summary>The model id as the provider's API names it.</summary>
        [JsonPropertyName("model")]
        public string? Model { get; set; }

        /// <summary>A display name, or null.</summary>
        [JsonPropertyName("model_name")]
        public string? ModelName { get; set; }

        /// <summary>Whether the model is deprecated.</summary>
        [JsonPropertyName("deprecated")]
        public bool Deprecated { get; set; }

        /// <summary>The pricing page the price was read from, or null.</summary>
        [JsonPropertyName("source_url")]
        public string? SourceUrl { get; set; }

        /// <summary>What the source says that the price fields cannot express, or null.</summary>
        [JsonPropertyName("notes")]
        public List<string>? Notes { get; set; }

        /// <summary>The price version in effect, or null.</summary>
        [JsonPropertyName("version")]
        public WeathertopVersion? Version { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopRateCard"/> class.
        /// </summary>
        public WeathertopRateCard()
        {
        }

        #endregion
    }
}
