namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Localization;

    /// <summary>
    /// The <c>/usage</c> view of the interactive shell.
    /// </summary>
    internal sealed class TuiUsageView
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private List<string>? _UsageFilterLabels;
        private List<Mux.Core.Sessions.SessionTag>? _UsageFilterTags;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiUsageView"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiUsageView(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Opens the usage view for all sessions.
        /// </summary>
        internal void OpenUsageView()
        {
            _UsageFilterLabels = null;
            _UsageFilterTags = null;

            if (_Context.UsageQuery == null)
            {
                _Shell.App.Modals.Push(new MuxBoxModal(Loc.T("tui.usage.title"), BuildUsageLines(), Loc.T("tui.usage.closeHint"), centered: false));
                return;
            }

            // The paged charts modal queries per range through this provider (it handles its own errors), so
            // the view stays a pure renderer and switching range re-queries without reopening.
            PushUsageCharts();
        }

        /// <summary>
        /// Slash-argument handler: "/usage label &lt;label&gt;" or "/usage tag &lt;key:value&gt;" opens the usage charts
        /// scoped to a label or tag. Any other (or empty) argument opens the unfiltered view.
        /// </summary>
        internal void OpenUsageViewFiltered(string argument)
        {
            _UsageFilterLabels = null;
            _UsageFilterTags = null;

            string text = (argument ?? string.Empty).Trim();
            if (text.Length > 0)
            {
                int space = text.IndexOf(' ');
                string keyword = (space < 0 ? text : text.Substring(0, space)).ToLowerInvariant();
                string rest = space < 0 ? string.Empty : text.Substring(space + 1).Trim();

                if (keyword == "label" && rest.Length > 0
                    && Mux.Core.Sessions.SessionMetadataNormalizer.TryNormalizeLabel(rest, out string label, out _))
                {
                    _UsageFilterLabels = new List<string> { label };
                }
                else if (keyword == "tag" && rest.Length > 0
                    && Mux.Core.Sessions.SessionMetadataNormalizer.TryParseTag(rest, out Mux.Core.Sessions.SessionTag? tag, out _) && tag != null)
                {
                    _UsageFilterTags = new List<Mux.Core.Sessions.SessionTag> { tag };
                }
                else
                {
                    _Shell.WriteNotice(Loc.T("tui.usage.filterUsage"));
                    return;
                }
            }

            if (_Context.UsageQuery == null)
            {
                _Shell.App.Modals.Push(new MuxBoxModal(Loc.T("tui.usage.title"), BuildUsageLines(), Loc.T("tui.usage.closeHint"), centered: false));
                return;
            }

            PushUsageCharts();
        }

        #endregion

        #region Private-Methods

        // The paged charts modal queries per range, per dimension, and per drill-down bucket through these providers
        // (it handles their errors), so the view stays a pure renderer. The /usage label or tag filter is captured
        // here and applied to every query.
        private void PushUsageCharts()
        {
            UsageChartQueries queries = new UsageChartQueries(_Context.UsageQuery!, _UsageFilterLabels, _UsageFilterTags, _Shell.ShutdownToken);
            _Shell.App.Modals.Push(new UsageChartsModal(Loc.T("tui.usage.title"), queries.Load, Mux.Core.Telemetry.UsageRange.Day, queries.LoadDimension, queries.LoadCalls));
        }

        private List<string> BuildUsageLines()
        {
            List<string> lines = new List<string>();
            if (_Context.UsageQuery == null)
            {
                lines.Add(Loc.T("tui.usage.telemetryDisabled"));
                lines.Add(Loc.T("tui.usage.telemetryEnableHint"));
                return lines;
            }

            try
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                long day = 24L * 60L * 60L * 1000L;
                Mux.Core.Telemetry.UsageSummary today = _Context.UsageQuery.GetSummaryAsync(WindowFilter(now, day), _Shell.ShutdownToken).GetAwaiter().GetResult();
                Mux.Core.Telemetry.UsageSummary week = _Context.UsageQuery.GetSummaryAsync(WindowFilter(now, 7L * day), _Shell.ShutdownToken).GetAwaiter().GetResult();
                List<Mux.Core.Telemetry.UsageBreakdownRow> topModels = _Context.UsageQuery.GetBreakdownAsync("model", WindowFilter(now, 7L * day), _Shell.ShutdownToken).GetAwaiter().GetResult();

                lines.Add(Loc.T("tui.usage.last24Hours"));
                AddSummaryLines(lines, today.Metrics);
                lines.Add(string.Empty);
                lines.Add(Loc.T("tui.usage.last7Days"));
                AddSummaryLines(lines, week.Metrics);

                if (topModels.Count > 0)
                {
                    lines.Add(string.Empty);
                    lines.Add(Loc.T("tui.usage.topModels"));
                    int shown = 0;
                    foreach (Mux.Core.Telemetry.UsageBreakdownRow row in topModels)
                    {
                        if (shown >= 5)
                        {
                            break;
                        }

                        shown++;
                        lines.Add(Loc.T("tui.usage.topModelRow", row.Value, UsdShort(row.Metrics.CostUsd), TokShort(row.Metrics.TotalTokens)));
                    }
                }

                lines.Add(string.Empty);
                lines.Add(Loc.T("tui.usage.sharedDatabase"));
            }
            catch (Exception ex)
            {
                lines.Clear();
                lines.Add(Loc.T("tui.usage.readTelemetryFailed"));
                lines.Add(ex.Message);
            }

            return lines;
        }

        private static void AddSummaryLines(List<string> lines, Mux.Core.Telemetry.UsageMetrics m)
        {
            lines.Add(Loc.T("tui.usage.summaryTokens", TokShort(m.TotalTokens), TokShort(m.InputTokens), TokShort(m.OutputTokens)));
            lines.Add(Loc.T("tui.usage.summaryCost", UsdShort(m.CostUsd)));
            lines.Add(Loc.T("tui.usage.summaryCalls", m.Calls, m.Errors));
            lines.Add(Loc.T("tui.usage.summaryTtft", MsShort(m.AvgTtftMs), MsShort(m.P95TtftMs)));
            lines.Add(Loc.T("tui.usage.summaryLatency", MsShort(m.AvgTotalMs), MsShort(m.P95TotalMs)));
            lines.Add(Loc.T("tui.usage.summarySpeed", m.AvgTokensPerSec.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));
        }

        private static Mux.Core.Telemetry.UsageFilter WindowFilter(long nowMs, long spanMs)
        {
            return new Mux.Core.Telemetry.UsageFilter { FromUnixMs = nowMs - spanMs, ToUnixMs = nowMs };
        }

        private static string TokShort(long n)
        {
            if (n >= 1_000_000)
            {
                return (n / 1_000_000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "M";
            }

            if (n >= 1000)
            {
                return (n / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "k";
            }

            return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string UsdShort(double cost)
        {
            if (cost <= 0)
            {
                return "$0";
            }

            if (cost < 0.01)
            {
                return "$" + cost.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
            }

            return "$" + cost.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string MsShort(double ms)
        {
            if (ms <= 0)
            {
                return "-";
            }

            if (ms >= 1000)
            {
                return (ms / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";
            }

            return Math.Round(ms).ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms";
        }

        #endregion
    }
}
