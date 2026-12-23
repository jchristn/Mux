namespace Mux.Core.Models
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Settings for the Weathertop pricing provider (the <c>pricing.weathertop</c> group of <c>settings.json</c>):
    /// where the service is and which of its providers to read. Weathertop is a free, keyless JSON API; a refresh sends
    /// only provider names, never prompts or usage.
    /// <para>Thread safety: not thread-safe; treat an instance as a value read from disk.</para>
    /// </summary>
    public class WeathertopSettings
    {
        #region Private-Members

        private string _BaseUrl = DefaultBaseUrl;
        private List<string> _Providers = DefaultProviders();
        private int _TimeoutSeconds = 20;
        private int _MaxRetryAfterSeconds = 30;

        #endregion

        #region Public-Members

        /// <summary>The public Weathertop service.</summary>
        public const string DefaultBaseUrl = "https://weathertop.info";

        /// <summary>
        /// The service URL, without a trailing slash. Defaults to <c>https://weathertop.info</c>; set it to a self-hosted
        /// instance (Weathertop is open source). Blank resets to the default.
        /// </summary>
        [JsonPropertyName("baseUrl")]
        public string BaseUrl
        {
            get => _BaseUrl;
            set => _BaseUrl = String.IsNullOrWhiteSpace(value) ? DefaultBaseUrl : value.Trim().TrimEnd('/');
        }

        /// <summary>
        /// The Weathertop providers to read, in preference order: when several price the same model id and the endpoint's
        /// adapter does not pick one, the first listed wins. Entries are trimmed and lowercased; blanks and duplicates
        /// are dropped, and an empty list restores <see cref="DefaultProviders"/>. Never null.
        /// </summary>
        [JsonPropertyName("providers")]
        public List<string> Providers
        {
            get => _Providers;
            set => _Providers = NormalizeProviders(value);
        }

        /// <summary>
        /// Seconds one request may take before it is abandoned. Clamped to 1 through 300. Defaults to 20.
        /// </summary>
        [JsonPropertyName("timeoutSeconds")]
        public int TimeoutSeconds
        {
            get => _TimeoutSeconds;
            set => _TimeoutSeconds = Math.Clamp(value, 1, 300);
        }

        /// <summary>
        /// The most seconds a <c>429</c> answer's <c>Retry-After</c> is honored before the request gives up. Clamped to 0
        /// through 120. Defaults to 30; 0 never waits.
        /// </summary>
        [JsonPropertyName("maxRetryAfterSeconds")]
        public int MaxRetryAfterSeconds
        {
            get => _MaxRetryAfterSeconds;
            set => _MaxRetryAfterSeconds = Math.Clamp(value, 0, 120);
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopSettings"/> class with default values.
        /// </summary>
        public WeathertopSettings()
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The default providers: the APIs mux's adapters call, direct APIs first.
        /// </summary>
        /// <returns>A new list: <c>openai</c>, <c>anthropic</c>, <c>google</c>, <c>xai</c>, <c>google-vertex</c>.</returns>
        public static List<string> DefaultProviders()
        {
            return new List<string> { "openai", "anthropic", "google", "xai", "google-vertex" };
        }

        /// <summary>
        /// Normalize a provider list (see <see cref="Providers"/>).
        /// </summary>
        /// <param name="providers">The raw list. May be null.</param>
        /// <returns>The normalized list; never null or empty.</returns>
        public static List<string> NormalizeProviders(IEnumerable<string>? providers)
        {
            List<string> result = new List<string>();
            if (providers != null)
            {
                foreach (string raw in providers)
                {
                    string candidate = (raw ?? String.Empty).Trim().ToLowerInvariant();
                    if (candidate.Length > 0 && !result.Contains(candidate)) result.Add(candidate);
                }
            }

            return result.Any() ? result : DefaultProviders();
        }

        #endregion
    }
}
