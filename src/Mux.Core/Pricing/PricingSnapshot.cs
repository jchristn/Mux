namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Every price one pricing provider returned at one moment, keyed by model id. Saved to
    /// <c>pricing-cache/&lt;provider&gt;.json</c> so cost stays computable offline.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingSnapshot
    {
        #region Private-Members

        private string _Provider = String.Empty;
        private Dictionary<string, PricingSnapshotEntry> _Models = new Dictionary<string, PricingSnapshotEntry>(StringComparer.OrdinalIgnoreCase);
        private List<string> _Warnings = new List<string>();
        private List<string> _FallbackProviders = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>The current snapshot file format.</summary>
        public const int CurrentFormat = 1;

        /// <summary>The snapshot file format. Defaults to <see cref="CurrentFormat"/>.</summary>
        [JsonPropertyName("format")]
        public int Format { get; set; } = CurrentFormat;

        /// <summary>The registry name of the pricing provider. Never null.</summary>
        [JsonPropertyName("provider")]
        public string Provider
        {
            get => _Provider;
            set => _Provider = value ?? String.Empty;
        }

        /// <summary>When the prices were fetched, in UTC.</summary>
        [JsonPropertyName("fetchedUtc")]
        public DateTime FetchedUtc { get; set; }

        /// <summary>The service the prices came from, or null.</summary>
        [JsonPropertyName("sourceUrl")]
        public string? SourceUrl { get; set; }

        /// <summary>The prices, keyed case-insensitively by model id. Never null.</summary>
        [JsonPropertyName("models")]
        public Dictionary<string, PricingSnapshotEntry> Models
        {
            get => _Models;
            set => _Models = value == null
                ? new Dictionary<string, PricingSnapshotEntry>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, PricingSnapshotEntry>(value, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Problems that did not stop the fetch (a provider that failed, a tier that was not applied). Never null.</summary>
        [JsonPropertyName("warnings")]
        public List<string> Warnings
        {
            get => _Warnings;
            set => _Warnings = value ?? new List<string>();
        }

        /// <summary>Upstream providers whose prices came from a third-party fallback dataset, not the official page. Never null.</summary>
        [JsonPropertyName("fallbackProviders")]
        public List<string> FallbackProviders
        {
            get => _FallbackProviders;
            set => _FallbackProviders = value ?? new List<string>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingSnapshot"/> class.
        /// </summary>
        public PricingSnapshot()
        {
        }

        #endregion
    }
}
