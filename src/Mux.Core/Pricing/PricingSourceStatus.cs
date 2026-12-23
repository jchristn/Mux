namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The state of the configured pricing source, as every surface shows it: which source, how fresh its prices are, the
    /// last refresh and its error, and how many models each layer prices.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingSourceStatus
    {
        #region Private-Members

        private List<string> _Providers = new List<string>();
        private List<string> _FallbackProviders = new List<string>();
        private List<string> _Warnings = new List<string>();
        private List<string> _Notices = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>The configured source name, for example <c>file</c> or <c>weathertop</c>. Never null.</summary>
        [JsonPropertyName("source")]
        public string Source { get; set; } = string.Empty;

        /// <summary>The source's display name; the source name when it is not registered. Never null.</summary>
        [JsonPropertyName("displayName")]
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>Whether a provider is registered under the source name.</summary>
        [JsonPropertyName("known")]
        public bool Known { get; set; }

        /// <summary>Whether the source fetches over the network.</summary>
        [JsonPropertyName("remote")]
        public bool Remote { get; set; }

        /// <summary>True when a provider source is configured but <c>pricing.json</c> applies (no snapshot yet, or unknown source).</summary>
        [JsonPropertyName("usingFallback")]
        public bool UsingFallback { get; set; }

        /// <summary>How many models the effective table prices.</summary>
        [JsonPropertyName("modelCount")]
        public int ModelCount { get; set; }

        /// <summary>How many models the cached snapshot prices; 0 without one.</summary>
        [JsonPropertyName("providerModelCount")]
        public int ProviderModelCount { get; set; }

        /// <summary>How many <c>pricing.json</c> entries are user overrides.</summary>
        [JsonPropertyName("overrideCount")]
        public int OverrideCount { get; set; }

        /// <summary>When the cached snapshot was fetched, in UTC, or null.</summary>
        [JsonPropertyName("fetchedUtc")]
        public DateTime? FetchedUtc { get; set; }

        /// <summary>The snapshot's age in hours, or null without one.</summary>
        [JsonPropertyName("ageHours")]
        public double? AgeHours { get; set; }

        /// <summary>Whether the snapshot is missing or older than the refresh interval (always false for <c>file</c>).</summary>
        [JsonPropertyName("stale")]
        public bool Stale { get; set; }

        /// <summary>Whether a background refresh is running in this process.</summary>
        [JsonPropertyName("refreshing")]
        public bool Refreshing { get; set; }

        /// <summary>When a refresh was last attempted, in UTC, or null.</summary>
        [JsonPropertyName("lastAttemptUtc")]
        public DateTime? LastAttemptUtc { get; set; }

        /// <summary>When a refresh last succeeded, in UTC, or null.</summary>
        [JsonPropertyName("lastSuccessUtc")]
        public DateTime? LastSuccessUtc { get; set; }

        /// <summary>Why the last attempt failed, or null.</summary>
        [JsonPropertyName("lastError")]
        public string? LastError { get; set; }

        /// <summary>The last failure's stable code, or null.</summary>
        [JsonPropertyName("lastErrorCode")]
        public string? LastErrorCode { get; set; }

        /// <summary>The refresh interval in hours.</summary>
        [JsonPropertyName("refreshHours")]
        public int RefreshHours { get; set; }

        /// <summary>Whether user overrides win over provider prices.</summary>
        [JsonPropertyName("overridesWin")]
        public bool OverridesWin { get; set; }

        /// <summary>Whether stale snapshots refresh in the background.</summary>
        [JsonPropertyName("autoRefresh")]
        public bool AutoRefresh { get; set; }

        /// <summary>Where the source's prices come from (a URL or file name), or null.</summary>
        [JsonPropertyName("sourceUrl")]
        public string? SourceUrl { get; set; }

        /// <summary>The upstream providers read, in preference order (Weathertop). Never null.</summary>
        [JsonPropertyName("providers")]
        public List<string> Providers
        {
            get => _Providers;
            set => _Providers = value ?? new List<string>();
        }

        /// <summary>Upstream providers served from fallback data. Never null.</summary>
        [JsonPropertyName("fallbackProviders")]
        public List<string> FallbackProviders
        {
            get => _FallbackProviders;
            set => _FallbackProviders = value ?? new List<string>();
        }

        /// <summary>Warnings from the last successful fetch. Never null.</summary>
        [JsonPropertyName("warnings")]
        public List<string> Warnings
        {
            get => _Warnings;
            set => _Warnings = value ?? new List<string>();
        }

        /// <summary>Things a user should know about the effective table. Never null.</summary>
        [JsonPropertyName("notices")]
        public List<string> Notices
        {
            get => _Notices;
            set => _Notices = value ?? new List<string>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingSourceStatus"/> class.
        /// </summary>
        public PricingSourceStatus()
        {
        }

        #endregion
    }
}
