namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One upstream provider Weathertop prices. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopProviderInfo
    {
        #region Public-Members

        /// <summary>The provider id, for example <c>openai</c>.</summary>
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        /// <summary>A display name.</summary>
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        /// <summary>How many models it prices.</summary>
        [JsonPropertyName("models")]
        public int Models { get; set; }

        /// <summary>True while the official page could not be read and prices come from a third-party dataset.</summary>
        [JsonPropertyName("fallback")]
        public bool Fallback { get; set; }

        /// <summary>Warnings about the provider, or null.</summary>
        [JsonPropertyName("warnings")]
        public List<string>? Warnings { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopProviderInfo"/> class.
        /// </summary>
        public WeathertopProviderInfo()
        {
        }

        #endregion
    }
}
