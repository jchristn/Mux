namespace Mux.Core.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Spend caps (the <c>limits</c> group of <c>settings.json</c>). When a cap is reached the run stops cleanly before
    /// its next model call with status <c>budget_exceeded</c> and error code <c>spend_cap_reached</c>. Cost comes from
    /// the effective pricing table; a model with no price counts as $0, with a warning. Both caps are off by default.
    /// <para>Thread safety: not thread-safe; treat an instance as a value read from disk.</para>
    /// </summary>
    public class LimitsSettings
    {
        #region Private-Members

        private double? _MaxRunUsd = null;
        private double? _MaxDailyUsd = null;

        #endregion

        #region Public-Members

        /// <summary>The most one run may spend, in US dollars. Null (the default) or 0 or less turns the cap off.</summary>
        [JsonPropertyName("maxRunUsd")]
        public double? MaxRunUsd
        {
            get => _MaxRunUsd;
            set => _MaxRunUsd = Positive(value);
        }

        /// <summary>
        /// The most this machine may spend in a local calendar day, in US dollars, counting usage telemetry plus the
        /// current run. Null (the default) or 0 or less turns the cap off. Needs usage telemetry for earlier runs.
        /// </summary>
        [JsonPropertyName("maxDailyUsd")]
        public double? MaxDailyUsd
        {
            get => _MaxDailyUsd;
            set => _MaxDailyUsd = Positive(value);
        }

        /// <summary>True when either cap is set.</summary>
        [JsonIgnore]
        public bool Enabled => _MaxRunUsd.HasValue || _MaxDailyUsd.HasValue;

        #endregion

        #region Public-Methods

        /// <summary>
        /// A copy.
        /// </summary>
        /// <returns>The copy.</returns>
        public LimitsSettings Clone()
        {
            return new LimitsSettings { MaxRunUsd = _MaxRunUsd, MaxDailyUsd = _MaxDailyUsd };
        }

        #endregion

        #region Private-Methods

        private static double? Positive(double? value)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || value.Value <= 0) return null;
            return double.IsPositiveInfinity(value.Value) ? null : value.Value;
        }

        #endregion
    }
}
