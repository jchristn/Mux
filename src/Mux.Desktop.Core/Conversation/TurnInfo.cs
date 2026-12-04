namespace Mux.Desktop.Conversation
{
    using System;
    using System.Globalization;
    using Mux.Localization;

    /// <summary>
    /// The telemetry shown under a finished chat turn: timing (time to first token, streaming, total), token
    /// counts, agent steps, tool calls, errors, the estimated context size, and the run status. Builds the
    /// one-line summary on the turn's info button and the multi-line details shown when it is opened.
    /// </summary>
    public sealed class TurnInfo
    {
        #region Public-Members

        /// <summary>The whole turn's duration, in milliseconds.</summary>
        public long TotalMs { get; set; }

        /// <summary>The first model call's time to first token, excluding preparation; null when unavailable.</summary>
        public long? TtftMs { get; set; }

        /// <summary>Input (prompt) tokens.</summary>
        public int InputTokens { get; set; }

        /// <summary>Output (completion) tokens.</summary>
        public int OutputTokens { get; set; }

        /// <summary>Total tokens.</summary>
        public int TotalTokens { get; set; }

        /// <summary>Primary model calls in this turn, or null for older events.</summary>
        public int? ModelCalls { get; set; }

        /// <summary>Agent loop steps completed.</summary>
        public int Steps { get; set; }

        /// <summary>Tool calls made.</summary>
        public int ToolCalls { get; set; }

        /// <summary>Errors raised during the turn.</summary>
        public int Errors { get; set; }

        /// <summary>The estimated context size after the turn, in tokens.</summary>
        public int ContextTokens { get; set; }

        /// <summary>The run status (for example <c>completed</c>).</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>
        /// Sum of the model calls' streaming durations, excluding tools and approval waits.
        /// Null when any call lacks timing; never inferred from the total turn duration.
        /// </summary>
        public long? StreamingMs { get; set; }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The compact label shown under the turn in English, for example
        /// <c>ⓘ  1.2 s · 345 tokens processed · 2 model calls</c>.
        /// </summary>
        /// <returns>The summary label.</returns>
        public string BuildSummary()
        {
            return BuildSummary(null);
        }

        /// <summary>
        /// The compact label shown under the turn in a translator's language, for example
        /// <c>ⓘ  1.2 s · 345 tokens processed · 2 model calls</c> in English.
        /// </summary>
        /// <param name="translator">The translator for the display language, or null for English.</param>
        /// <returns>The summary label.</returns>
        public string BuildSummary(Translator? translator)
        {
            Translator text = translator ?? _English;
            string summary = text.Plural("turn.info.summary", TotalTokens, FormatMs(TotalMs));
            if (ModelCalls.HasValue)
            {
                summary += " · " + text.Plural("turn.info.modelCalls", ModelCalls.Value);
            }

            return summary;
        }

        /// <summary>
        /// The multi-line details. <paramref name="timingFormat"/> takes time to first token, streaming, total,
        /// input, output, and total tokens; <paramref name="activityFormat"/> takes steps, tool calls, errors, context
        /// tokens, status, and model-call count. A missing or malformed localized format falls back to English, so the details always
        /// render.
        /// </summary>
        /// <param name="timingFormat">The localized timing and token format.</param>
        /// <param name="activityFormat">The localized steps, tools, errors, context, status, and model-call-count format.</param>
        /// <returns>The details text.</returns>
        public string BuildDetails(string? timingFormat, string? activityFormat)
        {
            string timing = SafeFormat(timingFormat, DefaultTimingFormat, FormatMetric(TtftMs), FormatMetric(StreamingMs), FormatMs(TotalMs), InputTokens, OutputTokens, TotalTokens);
            string activity = SafeFormat(activityFormat, DefaultActivityFormat, Steps, ToolCalls, Errors, ContextTokens, string.IsNullOrWhiteSpace(Status) ? "unknown" : Status, ModelCalls.HasValue ? ModelCalls.Value.ToString(CultureInfo.InvariantCulture) : "—");
            return timing + "\n" + activity;
        }

        /// <summary>
        /// Formats a duration as <c>450 ms</c> under a second, otherwise <c>1.2 s</c>.
        /// </summary>
        /// <param name="milliseconds">The duration in milliseconds.</param>
        /// <returns>The formatted duration.</returns>
        public static string FormatMs(long milliseconds)
        {
            if (milliseconds < 1000)
            {
                return Math.Max(0, milliseconds).ToString(CultureInfo.InvariantCulture) + " ms";
            }

            return (milliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";
        }

        #endregion

        #region Private-Members

        private static readonly Translator _English = new Translator(LocaleRegistry.SourceLocaleCode);

        private static string DefaultTimingFormat => _English.T("main.turnInfo.tip");
        private static string DefaultActivityFormat => _English.T("main.turnInfo.more");

        #endregion

        #region Private-Methods

        private static string FormatMetric(long? value)
        {
            return value.HasValue && value.Value >= 0 ? value.Value.ToString(CultureInfo.InvariantCulture) : "—";
        }

        private static string SafeFormat(string? format, string fallback, params object[] values)
        {
            if (!string.IsNullOrWhiteSpace(format))
            {
                try
                {
                    return string.Format(CultureInfo.CurrentCulture, format, values);
                }
                catch (FormatException)
                {
                }
            }

            return string.Format(CultureInfo.InvariantCulture, fallback, values);
        }

        #endregion
    }
}
