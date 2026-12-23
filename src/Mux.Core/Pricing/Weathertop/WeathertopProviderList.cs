namespace Mux.Core.Pricing.Weathertop
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The answer of <c>GET /v1/providers</c>. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopProviderList
    {
        #region Public-Members

        /// <summary>The providers, or null.</summary>
        [JsonPropertyName("providers")]
        public List<WeathertopProviderInfo>? Providers { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopProviderList"/> class.
        /// </summary>
        public WeathertopProviderList()
        {
        }

        #endregion
    }
}
