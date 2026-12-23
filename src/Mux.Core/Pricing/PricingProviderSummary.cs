namespace Mux.Core.Pricing
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// One registered pricing provider, as the surfaces list it.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingProviderSummary
    {
        #region Public-Members

        /// <summary>The registry name. Never null.</summary>
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>The display name. Never null.</summary>
        [JsonPropertyName("displayName")]
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>Where its prices come from. Never null.</summary>
        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        /// <summary>Whether it fetches over the network (cached and refreshed).</summary>
        [JsonPropertyName("remote")]
        public bool Remote { get; set; }

        /// <summary>Whether it can price usage exactly.</summary>
        [JsonPropertyName("supportsEstimates")]
        public bool SupportsEstimates { get; set; }

        /// <summary>Whether it is the configured source.</summary>
        [JsonPropertyName("active")]
        public bool Active { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingProviderSummary"/> class.
        /// </summary>
        public PricingProviderSummary()
        {
        }

        /// <summary>
        /// Summarize a provider.
        /// </summary>
        /// <param name="provider">The provider.</param>
        /// <param name="active">Whether it is the configured source.</param>
        /// <returns>The summary.</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="provider"/> is null.</exception>
        public static PricingProviderSummary From(IPricingProvider provider, bool active)
        {
            if (provider == null) throw new System.ArgumentNullException(nameof(provider));
            return new PricingProviderSummary
            {
                Name = provider.Name,
                DisplayName = provider.DisplayName,
                Description = provider.Description,
                Remote = provider.IsRemote,
                SupportsEstimates = provider.SupportsEstimates,
                Active = active
            };
        }

        #endregion
    }
}
