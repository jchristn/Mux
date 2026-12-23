namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Conversation;
    using Mux.Core.Jobs;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Content;

    /// <summary>
    /// Renders the ambient sidebar into a <see cref="Pane"/>: a session header (title + active endpoint
    /// name) followed by conversation telemetry — current status, this-turn timing/tokens, and
    /// session-wide totals. <see cref="Refresh"/> is idempotent (it clears and rewrites the pane from a
    /// snapshot) so it is safe to call on every turn boundary and streaming tick. Calls are serialized
    /// internally so concurrent refreshes do not interleave.
    /// </summary>
    public sealed class SidebarView
    {
        #region Private-Members

        private const int Width = 24;

        private readonly Pane _Pane;
        private readonly object _Sync = new object();
        private string _EffortLabel = string.Empty;
        private string _ThinkingLabel = string.Empty;
        private List<string> _LoopLines = new List<string>();
        private List<string> _ProcessLines = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>
        /// The active reasoning-effort label shown in the sidebar (for example "high" or "off"). Empty
        /// hides the row.
        /// </summary>
        public string EffortLabel
        {
            get => _EffortLabel;
            set => _EffortLabel = value ?? string.Empty;
        }

        /// <summary>
        /// The active thinking-display label shown in the sidebar ("on" or "off"). Empty hides the row.
        /// </summary>
        public string ThinkingLabel
        {
            get => _ThinkingLabel;
            set => _ThinkingLabel = value ?? string.Empty;
        }

        /// <summary>
        /// One line per active loop (see <see cref="FormatLoopLine"/>). Empty hides the LOOPS section.
        /// </summary>
        public List<string> LoopLines
        {
            get => _LoopLines;
            set => _LoopLines = value ?? new List<string>();
        }

        /// <summary>
        /// One line per background process (see <see cref="FormatProcessLine"/>). Empty hides the PROCESSES section.
        /// </summary>
        public List<string> ProcessLines
        {
            get => _ProcessLines;
            set => _ProcessLines = value ?? new List<string>();
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="SidebarView"/> class.
        /// </summary>
        /// <param name="pane">The sidebar pane to render into. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="pane"/> is null.</exception>
        public SidebarView(Pane pane)
        {
            _Pane = pane ?? throw new ArgumentNullException(nameof(pane));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Rewrites the sidebar from the current model and telemetry snapshot. The header is just the
        /// active model name (truncated to the sidebar width); everything else is telemetry.
        /// </summary>
        /// <param name="model">The active model name shown in the header.</param>
        /// <param name="stats">The conversation telemetry to display. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="stats"/> is null.</exception>
        public void Refresh(string model, ConversationStats stats)
        {
            if (stats is null) throw new ArgumentNullException(nameof(stats));

            lock (_Sync)
            {
                _Pane.Clear();
                _Pane.WriteLine(Text.From(Fit(string.IsNullOrWhiteSpace(model) ? "mux" : model)).Cyan().Bold());

                _Pane.WriteLine(Text.From(string.Empty));

                string status = Loc.T(stats.Busy ? "tui.sidebar.statusRunning" : "tui.sidebar.statusIdle");
                if (stats.Queued > 0)
                {
                    status = Loc.Plural("tui.sidebar.statusQueued", stats.Queued, status);
                }

                if (stats.Steering > 0)
                {
                    status = Loc.Plural("tui.sidebar.statusSteering", stats.Steering, status);
                }

                _Pane.WriteLine(Text.From(Fit(Loc.T("tui.sidebar.status"))).Bold());
                _Pane.WriteLine(Text.From(Fit(" " + status)).Dim());

                if (stats.TaskTotal > 0)
                {
                    _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.tasks"), stats.TaskCompleted + "/" + stats.TaskTotal))).Dim());
                }

                if (_EffortLabel.Length > 0)
                {
                    _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.effort"), _EffortLabel))).Dim());
                }

                if (_ThinkingLabel.Length > 0)
                {
                    _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.think"), _ThinkingLabel))).Dim());
                }

                if (TuiRoutingSession.Visible)
                {
                    _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.routing"), TuiRoutingSession.ActiveProfile ?? Loc.T("routing.cmd.off")))).Dim());
                    double? today = TuiRoutingSession.SpendTodayUsd;
                    if (today.HasValue) _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.spentToday"), Mux.Core.Agent.SpendCapGuard.Usd(today.Value)))).Dim());
                }

                if (_LoopLines.Count > 0)
                {
                    _Pane.WriteLine(Text.From(string.Empty));
                    _Pane.WriteLine(Text.From(Fit(Loc.T("tui.sidebar.loops"))).Bold());
                    foreach (string line in _LoopLines)
                    {
                        _Pane.WriteLine(Text.From(Fit(line)).Dim());
                    }
                }

                if (_ProcessLines.Count > 0)
                {
                    _Pane.WriteLine(Text.From(string.Empty));
                    _Pane.WriteLine(Text.From(Fit(Loc.T("tui.sidebar.processes"))).Bold());
                    foreach (string line in _ProcessLines)
                    {
                        _Pane.WriteLine(Text.From(Fit(line)).Dim());
                    }
                }

                _Pane.WriteLine(Text.From(string.Empty));
                _Pane.WriteLine(Text.From(Fit(Loc.T("tui.sidebar.thisTurn"))).Bold());
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.ttft"), FormatMs(stats.LastTtftMs)))));
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.stream"), FormatMs(stats.LastStreamMs)))));
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.context"), FormatTokens(stats.LastContextTokens)))));

                _Pane.WriteLine(Text.From(string.Empty));
                _Pane.WriteLine(Text.From(Fit(Loc.T("tui.sidebar.session"))).Bold());
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.turns"), stats.Turns.ToString()))));
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.ttftAverage"), FormatMs(AverageTtft(stats))))));
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.stream"), FormatMs(stats.SessionStreamMs)))));
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.inputTokens"), FormatTokens(stats.InputTokens)))));
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.outputTokens"), FormatTokens(stats.OutputTokens)))));
                _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.cachedTokens"), FormatTokens(stats.CachedTokens)))));

                // Only surface cost once there is spend to show, so a zero-cost session (local models, or
                // before any priced tokens) does not carry a "$—" row.
                if (stats.SessionCostUsd > 0)
                {
                    _Pane.WriteLine(Text.From(Fit(Row(Loc.T("tui.sidebar.cost"), FormatUsd(stats.SessionCostUsd)))));
                }
            }
        }

        /// <summary>
        /// Formats one active loop for the sidebar: id, pacing, iterations, and when it fires next, for example
        /// <c> L1 5m 3/50 in 4m12s</c>.
        /// </summary>
        /// <param name="loop">The loop. Must not be null.</param>
        /// <param name="now">The current time (UTC).</param>
        /// <returns>The line.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="loop"/> is null.</exception>
        public static string FormatLoopLine(LoopDefinition loop, DateTime now)
        {
            if (loop is null) throw new ArgumentNullException(nameof(loop));

            string pacing = loop.IsSelfPaced ? Loc.T("tui.sidebar.loopSelfPaced") : LoopCommand.FormatInterval(TimeSpan.FromSeconds(loop.IntervalSeconds!.Value));
            string state = loop.Status switch
            {
                LoopStatusEnum.Running => Loc.T("tui.sidebar.statusRunning"),
                LoopStatusEnum.Paused => Loc.T("tui.sidebar.loopPaused"),
                LoopStatusEnum.Scheduled => loop.NextFireUtc.HasValue && loop.NextFireUtc.Value > now ? Loc.T("tui.sidebar.loopNextIn", LoopCommand.FormatInterval(loop.NextFireUtc.Value - now)) : Loc.T("tui.sidebar.loopDue"),
                _ => Loc.T("tui.sidebar.loopDone")
            };

            return " " + loop.Id + " " + pacing + " " + loop.IterationCount + "/" + loop.MaxIterations + " " + state;
        }

        /// <summary>
        /// Formats one background process for the sidebar: a state glyph, the id, and the name or command, for example
        /// <c> ● p1 npm run dev</c> while running, <c> ○ p2 exit 1 pytest</c> after it exits.
        /// </summary>
        /// <param name="info">The process. Must not be null.</param>
        /// <returns>The line.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> is null.</exception>
        public static string FormatProcessLine(Mux.Core.Processes.BackgroundProcessInfo info)
        {
            if (info is null) throw new ArgumentNullException(nameof(info));

            string label = string.IsNullOrWhiteSpace(info.Name) ? info.Command : info.Name;
            if (info.Running)
            {
                return " ● " + info.Id + " " + label;
            }

            string state = info.StoppedByUser ? Loc.T("tui.sidebar.processStopped") : Loc.T("tui.sidebar.processExit", info.ExitCode.HasValue ? info.ExitCode.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "?");
            return " ○ " + info.Id + " " + state + " " + label;
        }

        #endregion

        #region Private-Methods

        private static long AverageTtft(ConversationStats stats)
        {
            return stats.TtftSamples > 0 ? stats.SessionTtftMs / stats.TtftSamples : -1;
        }

        private static string FormatUsd(double cost)
        {
            if (cost <= 0)
            {
                return "—";
            }

            if (cost < 0.01)
            {
                return "$" + cost.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
            }

            return "$" + cost.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Row(string label, string value)
        {
            return $" {label,-9}{value}";
        }

        private static string FormatMs(long ms)
        {
            if (ms < 0)
            {
                return "—";
            }

            if (ms < 1000)
            {
                return ms + " ms";
            }

            return (ms / 1000.0).ToString("0.0") + " s";
        }

        private static string FormatTokens(long tokens)
        {
            if (tokens <= 0)
            {
                return "—";
            }

            if (tokens < 1000)
            {
                return tokens.ToString();
            }

            return (tokens / 1000.0).ToString("0.0") + "k";
        }

        private static string Fit(string text)
        {
            string value = text ?? string.Empty;
            return value.Length <= Width ? value : value.Substring(0, Width - 1) + "…";
        }

        #endregion
    }
}
