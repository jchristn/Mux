namespace Mux.Core.Observability
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Diagnostics.Metrics;
    using System.IO;
    using Mux.Core.Endpoints;
    using Mux.Core.Settings;

    /// <summary>
    /// Telemetry for configuration writes (TEL-2): one count, duration, and <c>config write</c> span per locked write
    /// transaction of a configuration file (the per-record stores and <c>settings.json</c>), and one count per file change
    /// a configuration watcher reports. The <c>file</c> label is a fixed name such as <c>endpoints</c> or <c>settings</c>,
    /// never a path; record contents are never recorded.
    /// <para>Best-effort and thread safe: every member swallows its own failures and may be called concurrently.</para>
    /// </summary>
    public static class MuxConfigTelemetry
    {
        #region Public-Members

        /// <summary>Write outcome: the file was written.</summary>
        public const string OutcomeWritten = "written";

        /// <summary>Write outcome: the change left the file as it was, so nothing was written.</summary>
        public const string OutcomeUnchanged = "unchanged";

        /// <summary>Write outcome: the change refused the edit (not found, conflict, failed precondition, invalid value).</summary>
        public const string OutcomeRejected = "rejected";

        #endregion

        #region Private-Members

        private static readonly Dictionary<string, string> _Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { SettingsStore.FileName, "settings" },
            { EndpointStore.FileName, "endpoints" },
            { McpServerStore.FileName, "mcp_servers" },
            { PromptStore.FileName, "prompts" },
            { PromptStore.SystemPromptFileName, "system_prompt" },
            { SubagentStore.FileName, "subagents" },
            { HookStore.FileName, "hooks" },
            { KeybindingStore.FileName, "keybindings" },
            { PricingStore.FileName, "pricing" },
            { SkillIndexStore.FileName, "skills" }
        };

        private static readonly Counter<long> _Writes = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.ConfigWrites, "{write}", "Configuration file write transactions by file and outcome.");
        private static readonly Histogram<double> _WriteDuration = MuxTelemetry.Meter.CreateHistogram<double>(MuxTelemetryNames.ConfigWriteDuration, "s", "Configuration write duration, lock wait included.");
        private static readonly Counter<long> _FileChanges = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.ConfigFileChanges, "{change}", "Configuration file changes reported by watchers, by file.");

        #endregion

        #region Public-Methods

        /// <summary>
        /// The bounded label for a configuration file name or path.
        /// </summary>
        /// <param name="fileName">The file name or path.</param>
        /// <returns>A fixed name such as <c>endpoints</c>, or <c>other</c>.</returns>
        public static string FileLabel(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return "other";
            string name = Path.GetFileName(fileName);
            return _Files.TryGetValue(name, out string? label) ? label : "other";
        }

        /// <summary>
        /// Starts the <c>config write</c> span for one write transaction. Never throws.
        /// </summary>
        /// <param name="fileName">The file name or path (only the file label goes on the span).</param>
        /// <returns>The span, or null when nothing is listening.</returns>
        public static Activity? StartWrite(string? fileName)
        {
            Activity? span = MuxTelemetry.StartActivity("config write");
            MuxTelemetry.SetTag(span, MuxTelemetryNames.AttrConfigFile, FileLabel(fileName));
            return span;
        }

        /// <summary>
        /// Records the end of a write transaction and stops its span. Never throws.
        /// </summary>
        /// <param name="span">The span from <see cref="StartWrite"/>, or null.</param>
        /// <param name="fileName">The file name or path.</param>
        /// <param name="outcome"><see cref="OutcomeWritten"/>, <see cref="OutcomeUnchanged"/>, or an outcome from <see cref="OutcomeOf"/>.</param>
        /// <param name="startTimestamp">The <see cref="Stopwatch.GetTimestamp"/> value when the transaction began.</param>
        public static void RecordWrite(Activity? span, string? fileName, string outcome, long startTimestamp)
        {
            try
            {
                TagList tags = new TagList
                {
                    { MuxTelemetryNames.LabelFile, FileLabel(fileName) },
                    { MuxTelemetryNames.LabelOutcome, MuxTelemetry.SanitizeCode(outcome) }
                };
                _Writes.Add(1, tags);
                _WriteDuration.Record(MuxTelemetry.SecondsSince(startTimestamp), tags);
                if (outcome == OutcomeWritten || outcome == OutcomeUnchanged || outcome == OutcomeRejected) MuxTelemetry.SetOk(span);
                else MuxTelemetry.SetError(span, outcome);
            }
            catch (Exception)
            {
            }
            finally
            {
                MuxTelemetry.Stop(span);
            }
        }

        /// <summary>
        /// The outcome for a write that threw: <c>timeout</c> for a busy lock, <c>cancelled</c>, <c>error</c> for an
        /// unreadable or unwritable file, and <see cref="OutcomeRejected"/> for anything the change itself refused.
        /// </summary>
        /// <param name="exception">The exception.</param>
        /// <returns>The outcome label.</returns>
        public static string OutcomeOf(Exception exception)
        {
            if (exception is TimeoutException) return MuxTelemetryNames.OutcomeTimeout;
            if (exception is OperationCanceledException) return MuxTelemetryNames.OutcomeCancelled;
            if (exception is IOException || exception is UnauthorizedAccessException || exception is ConfigFileJsonException) return MuxTelemetryNames.OutcomeError;
            return OutcomeRejected;
        }

        /// <summary>
        /// Records one file change a configuration watcher reported. Never throws.
        /// </summary>
        /// <param name="fileName">The changed file's name.</param>
        public static void RecordFileChange(string? fileName)
        {
            try
            {
                _FileChanges.Add(1, new KeyValuePair<string, object?>(MuxTelemetryNames.LabelFile, FileLabel(fileName)));
            }
            catch (Exception)
            {
            }
        }

        #endregion
    }
}
