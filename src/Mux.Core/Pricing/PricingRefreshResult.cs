namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The outcome of one pricing refresh.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingRefreshResult
    {
        #region Private-Members

        private List<string> _Warnings = new List<string>();
        private List<string> _FallbackProviders = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>The source that was refreshed. Never null.</summary>
        [JsonPropertyName("source")]
        public string Source { get; set; } = string.Empty;

        /// <summary>Whether a new snapshot was fetched and cached.</summary>
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        /// <summary>Whether nothing was fetched because the source needs no refresh (for example <c>file</c>).</summary>
        [JsonPropertyName("skipped")]
        public bool Skipped { get; set; }

        /// <summary>A one-line summary for people. Never null.</summary>
        [JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        /// <summary>The failure's stable code, or null on success.</summary>
        [JsonPropertyName("errorCode")]
        public string? ErrorCode { get; set; }

        /// <summary>How many models the new snapshot prices; 0 when nothing was cached.</summary>
        [JsonPropertyName("modelCount")]
        public int ModelCount { get; set; }

        /// <summary>When the new snapshot was fetched, in UTC, or null.</summary>
        [JsonPropertyName("fetchedUtc")]
        public DateTime? FetchedUtc { get; set; }

        /// <summary>Warnings from the fetch. Never null.</summary>
        [JsonPropertyName("warnings")]
        public List<string> Warnings
        {
            get => _Warnings;
            set => _Warnings = value ?? new List<string>();
        }

        /// <summary>Upstream providers served from fallback data. Never null.</summary>
        [JsonPropertyName("fallbackProviders")]
        public List<string> FallbackProviders
        {
            get => _FallbackProviders;
            set => _FallbackProviders = value ?? new List<string>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingRefreshResult"/> class.
        /// </summary>
        public PricingRefreshResult()
        {
        }

        #endregion
    }
}
