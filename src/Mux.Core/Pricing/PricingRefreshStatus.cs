namespace Mux.Core.Pricing
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The last refresh attempt of one pricing provider, saved beside its snapshot as
    /// <c>pricing-cache/&lt;provider&gt;.status.json</c>, so every process sees when it last tried, whether it worked,
    /// and why not, and a failing service is not retried on every read.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingRefreshStatus
    {
        #region Public-Members

        /// <summary>The provider's registry name. May be empty.</summary>
        [JsonPropertyName("provider")]
        public string Provider { get; set; } = string.Empty;

        /// <summary>When a refresh was last attempted, in UTC, or null when never.</summary>
        [JsonPropertyName("lastAttemptUtc")]
        public DateTime? LastAttemptUtc { get; set; }

        /// <summary>When a refresh last succeeded, in UTC, or null when never.</summary>
        [JsonPropertyName("lastSuccessUtc")]
        public DateTime? LastSuccessUtc { get; set; }

        /// <summary>Why the last attempt failed, or null when it succeeded.</summary>
        [JsonPropertyName("lastError")]
        public string? LastError { get; set; }

        /// <summary>The last failure's stable code (see <see cref="PricingProviderException.Code"/>), or null.</summary>
        [JsonPropertyName("lastErrorCode")]
        public string? LastErrorCode { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingRefreshStatus"/> class.
        /// </summary>
        public PricingRefreshStatus()
        {
        }

        #endregion
    }
}
