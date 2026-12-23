namespace Mux.Core.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Where usage cost comes from (the <c>pricing</c> group of <c>settings.json</c>): the pricing provider, how often
    /// its cached snapshot is refreshed, and whether <c>pricing.json</c> entries win over the provider's prices. The
    /// default source is <c>file</c>, which prices usage from <c>pricing.json</c> exactly as before. Values are validated
    /// and clamped on assignment.
    /// <para>Thread safety: not thread-safe; treat an instance as a value read from disk.</para>
    /// </summary>
    public class PricingSettings
    {
        #region Private-Members

        private string _Source = FileSource;
        private int _RefreshHours = 24;
        private bool _OverridesWin = true;
        private bool _AutoRefresh = true;
        private WeathertopSettings _Weathertop = new WeathertopSettings();

        #endregion

        #region Public-Members

        /// <summary>The default source: <c>pricing.json</c> only.</summary>
        public const string FileSource = "file";

        /// <summary>The fewest hours between automatic refreshes.</summary>
        public const int MinRefreshHours = 1;

        /// <summary>The most hours between automatic refreshes (one week).</summary>
        public const int MaxRefreshHours = 168;

        /// <summary>
        /// The pricing provider by registry name, lowercase: <c>file</c> (the default; <c>pricing.json</c> and the curated
        /// defaults) or <c>weathertop</c> (live list prices from https://weathertop.info). Blank resets to <c>file</c>. A
        /// name no provider is registered under is kept, so a provider added later works, and is reported as unknown.
        /// </summary>
        [JsonPropertyName("source")]
        public string Source
        {
            get => _Source;
            set => _Source = String.IsNullOrWhiteSpace(value) ? FileSource : value.Trim().ToLowerInvariant();
        }

        /// <summary>
        /// Hours after which a provider snapshot is stale and refreshed in the background. Clamped to 1 through 168.
        /// Defaults to 24.
        /// </summary>
        [JsonPropertyName("refreshHours")]
        public int RefreshHours
        {
            get => _RefreshHours;
            set => _RefreshHours = Math.Clamp(value, MinRefreshHours, MaxRefreshHours);
        }

        /// <summary>
        /// Whether a <c>pricing.json</c> entry the user set (one that differs from the seeded defaults) wins over the
        /// provider's price for that model. Defaults to true. When false the provider wins and <c>pricing.json</c> only
        /// fills models the provider does not price.
        /// </summary>
        [JsonPropertyName("overridesWin")]
        public bool OverridesWin
        {
            get => _OverridesWin;
            set => _OverridesWin = value;
        }

        /// <summary>
        /// Whether a stale snapshot is refreshed automatically in the background when pricing is read. Defaults to true.
        /// When false, only <c>mux pricing refresh</c> and the Refresh actions fetch prices.
        /// </summary>
        [JsonPropertyName("autoRefresh")]
        public bool AutoRefresh
        {
            get => _AutoRefresh;
            set => _AutoRefresh = value;
        }

        /// <summary>
        /// Settings for the Weathertop provider. Never null.
        /// </summary>
        [JsonPropertyName("weathertop")]
        public WeathertopSettings Weathertop
        {
            get => _Weathertop;
            set => _Weathertop = value ?? new WeathertopSettings();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingSettings"/> class with default values.
        /// </summary>
        public PricingSettings()
        {
        }

        #endregion
    }
}
