namespace Mux.Core.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The <c>when</c> part of a routing rule: every condition that is set must hold for the rule to match. A rule
    /// with no condition set (or no <c>when</c> at all) matches every call and is the catch-all.
    /// <para>Thread safety: not thread-safe; treat an instance as a value read from disk.</para>
    /// </summary>
    public class RoutingCondition
    {
        #region Private-Members

        private string? _Mode = null;
        private string? _Subagent = null;
        private string? _CallKind = null;
        private int? _ContextAbovePercent = null;
        private double? _SpendTodayAboveUsd = null;

        #endregion

        #region Public-Members

        /// <summary>
        /// The run mode the call must be in: <c>plan</c> or <c>normal</c>. Trimmed and lowercased; blank means any mode.
        /// </summary>
        [JsonPropertyName("mode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Mode
        {
            get => _Mode;
            set => _Mode = Normalize(value);
        }

        /// <summary>
        /// A glob (<c>*</c>, <c>?</c>, <c>|</c> for alternatives) over the subagent name. Set, the rule matches only calls
        /// made inside a subagent with a matching name (<c>*</c> matches any subagent). Blank means any caller.
        /// </summary>
        [JsonPropertyName("subagent"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Subagent
        {
            get => _Subagent;
            set => _Subagent = String.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// The kind of call: <c>main</c> (the agent loop), <c>compaction</c>, <c>summary</c> (large-file summaries), or
        /// <c>title</c> (conversation titles). Trimmed and lowercased; blank means any kind.
        /// </summary>
        [JsonPropertyName("callKind"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CallKind
        {
            get => _CallKind;
            set => _CallKind = Normalize(value);
        }

        /// <summary>
        /// Matches when the working context uses more than this percent of the usable context window. Clamped to 1
        /// through 100; null means no context condition.
        /// </summary>
        [JsonPropertyName("contextAbovePercent"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? ContextAbovePercent
        {
            get => _ContextAbovePercent;
            set => _ContextAbovePercent = value.HasValue ? Math.Clamp(value.Value, 1, 100) : null;
        }

        /// <summary>
        /// Matches when today's spend (local day, from usage telemetry plus this run) is above this many US dollars.
        /// Floored at 0; null means no spend condition.
        /// </summary>
        [JsonPropertyName("spendTodayAboveUsd"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? SpendTodayAboveUsd
        {
            get => _SpendTodayAboveUsd;
            set => _SpendTodayAboveUsd = value.HasValue ? Math.Max(0, value.Value) : null;
        }

        /// <summary>True when no condition is set, so the rule matches every call.</summary>
        [JsonIgnore]
        public bool IsEmpty => _Mode == null && _Subagent == null && _CallKind == null && !_ContextAbovePercent.HasValue && !_SpendTodayAboveUsd.HasValue;

        #endregion

        #region Public-Methods

        /// <summary>
        /// A deep copy.
        /// </summary>
        /// <returns>The copy.</returns>
        public RoutingCondition Clone()
        {
            return new RoutingCondition
            {
                Mode = _Mode,
                Subagent = _Subagent,
                CallKind = _CallKind,
                ContextAbovePercent = _ContextAbovePercent,
                SpendTodayAboveUsd = _SpendTodayAboveUsd
            };
        }

        #endregion

        #region Private-Methods

        private static string? Normalize(string? value)
        {
            return String.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
        }

        #endregion
    }
}
