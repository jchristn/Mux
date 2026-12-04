namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Mux.Core.Jobs;
    using Mux.Localization;

    /// <summary>
    /// Recurring prompts (<c>/loop</c>, <c>/loops</c>) for the interactive shell.
    /// </summary>
    internal sealed class TuiLoopsController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private int _LoopTickBusy;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiLoopsController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiLoopsController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Fires the earliest due loop iteration now if the shell is idle. The run loop does this once a second;
        /// tests call it directly to drive loops deterministically.
        /// </summary>
        internal void TickLoops()
        {
            OnLoopTick();
        }

        /// <summary>
        /// Slash-argument handler ("/trust [all|playbooks|ignore|reset]"): record a trust decision for the
        /// project containing the working directory, or report the current one when called bare.
        /// </summary>
        internal void HandleLoopArgument(string argument)
        {
            if (_Context.Loops == null)
            {
                _Shell.WriteNotice(Loc.T("tui.loops.unavailable"));
                return;
            }

            if (string.IsNullOrWhiteSpace(argument))
            {
                _Shell.WriteNotice(LoopCommand.Usage);
                WriteLoopList();
                return;
            }

            if (!LoopCommand.TryParse(argument, out LoopCommand? command, out string error) || command == null)
            {
                _Shell.WriteNotice(Loc.T("tui.presentation.warning", error));
                return;
            }

            LoopDefinition loop;
            try
            {
                loop = _Context.Loops.Create(command.Prompt, command.Interval, command.MaxIterations);
            }
            catch (ArgumentException ex)
            {
                _Shell.WriteNotice(Loc.T("tui.presentation.warning", ex.Message.Split(" (Parameter")[0]));
                return;
            }

            string pacing = loop.IsSelfPaced
                ? Loc.T("tui.loops.selfPaced")
                : Loc.T("tui.loops.every", LoopCommand.FormatInterval(TimeSpan.FromSeconds(loop.IntervalSeconds!.Value)));
            bool capped = command.MaxIterations.HasValue && command.MaxIterations.Value > loop.MaxIterations;
            _Shell.WriteNotice(Loc.Plural(capped ? "tui.loops.createdCapped" : "tui.loops.created", loop.MaxIterations, loop.Id, pacing));
            _Controllers.Session.AutoSave();
            _Shell.RefreshSidebar();
            OnLoopTick();
        }

        /// <summary>
        /// Handles <c>/loops</c>: lists loops, or pauses, resumes, or removes one.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void HandleLoopsArgument(string argument)
        {
            if (_Context.Loops == null)
            {
                _Shell.WriteNotice(Loc.T("tui.loops.unavailable"));
                return;
            }

            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string target = parts.Length > 1 ? parts[1] : string.Empty;
            if (verb == "list")
            {
                WriteLoopList();
                return;
            }

            if (verb != "cancel" && verb != "stop" && verb != "pause" && verb != "resume")
            {
                _Shell.WriteNotice(Loc.T("tui.loops.usage"));
                return;
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                _Shell.WriteNotice(Loc.T(verb == "pause" || verb == "resume" ? "tui.loops.nameLoop" : "tui.loops.nameLoopOrAll", verb));
                return;
            }

            bool changed;
            string done;
            if ((verb == "cancel" || verb == "stop") && string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                int count = _Context.Loops.CancelAll();
                changed = count > 0;
                done = Loc.Plural("tui.loops.stoppedAll", count);
            }
            else
            {
                LoopDefinition? loop = _Context.Loops.Get(target);
                if (loop == null)
                {
                    _Shell.WriteNotice(Loc.T("tui.loops.notFound", target));
                    return;
                }

                switch (verb)
                {
                    case "pause":
                        changed = _Context.Loops.Pause(loop.Id);
                        done = changed ? Loc.T("tui.loops.paused", loop.Id) : Loc.T("tui.loops.cannotPause", loop.Id, StatusLabel(loop.Status));
                        break;
                    case "resume":
                        changed = _Context.Loops.Resume(loop.Id);
                        done = changed ? Loc.T("tui.loops.resumed", loop.Id) : Loc.T("tui.loops.notPaused", loop.Id, StatusLabel(loop.Status));
                        break;
                    default:
                        changed = _Context.Loops.Cancel(loop.Id);
                        done = changed
                            ? Loc.T(loop.Status == LoopStatusEnum.Running ? "tui.loops.stoppedRunning" : "tui.loops.stopped", loop.Id)
                            : Loc.T("tui.loops.alreadyEnded", loop.Id);
                        break;
                }
            }

            _Shell.WriteNotice(Loc.T(changed ? "tui.presentation.success" : "tui.presentation.warning", done));
            if (changed)
            {
                _Controllers.Session.AutoSave();
                _Shell.RefreshSidebar();
                OnLoopTick();
            }
        }

        /// <summary>
        /// Builds the sidebar lines describing the scheduled loops.
        /// </summary>
        /// <returns>The lines; empty when there are none.</returns>
        internal List<string> BuildLoopLines()
        {
            List<string> lines = new List<string>();
            if (_Context.Loops == null)
            {
                return lines;
            }

            DateTime now = _Context.Loops.UtcNow;
            foreach (LoopDefinition loop in _Context.Loops.Snapshot())
            {
                lines.Add(SidebarView.FormatLoopLine(loop, now));
            }

            return lines;
        }

        /// <summary>
        /// Fires the earliest due loop iteration when the shell is idle (no turn running, nothing queued, queue not
        /// paused for editing), so loop turns never interleave with typed prompts. Runs on a timer thread; the busy
        /// flag keeps ticks from overlapping.
        /// </summary>
        internal void OnLoopTick()
        {
            LoopScheduler? loops = _Context.Loops;
            if (loops == null || _Context.Disposed || _Shell.ShutdownToken.IsCancellationRequested)
            {
                return;
            }

            if (Interlocked.Exchange(ref _LoopTickBusy, 1) == 1)
            {
                return;
            }

            try
            {
                LoopDefinition? started = null;
                lock (_Shell.Sync)
                {
                    if (!_Context.TurnInFlight && !_Context.QueuePaused && _Context.PendingPrompts.Count == 0)
                    {
                        foreach (LoopDefinition due in loops.GetDue())
                        {
                            started = loops.TryBegin(due.Id);
                            if (started != null)
                            {
                                _Context.TurnInFlight = true;
                                _Context.ActiveLoopId = started.Id;
                                break;
                            }
                        }
                    }
                }

                if (started == null)
                {
                    if (loops.HasLiveLoops())
                    {
                        _Shell.RefreshSidebar();
                    }

                    return;
                }

                string prompt = loops.BuildIterationPrompt(started);
                if (_Context.PluginRegistry != null && _Context.PluginRegistry.HooksFor(Mux.Core.Plugins.HookEventEnum.UserPromptSubmit).Count > 0 && !_Controllers.Hooks.PassesPromptSubmitHooks(prompt))
                {
                    lock (_Shell.Sync)
                    {
                        _Context.TurnInFlight = false;
                        _Context.ActiveLoopId = null;
                    }

                    loops.Complete(started.Id, failed: true);
                    _Shell.WriteNotice(Loc.T("tui.loops.hookBlocked", started.Id));
                    _Shell.RefreshSidebar();
                    return;
                }

                _Shell.WriteNotice(Loc.Plural("tui.loops.iterationStarted", started.MaxIterations, started.Id, started.IterationCount));
                _Controllers.Turns.RunTurn(prompt);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.loops.tickFailed", ex.Message));
            }
            finally
            {
                Interlocked.Exchange(ref _LoopTickBusy, 0);
            }
        }

        /// <summary>
        /// Reports a finished loop iteration to the scheduler and tells the user what happens next. A turn that was
        /// cancelled, or that ended with neither an answer nor a completion, counts as failed and pauses the loop.
        /// </summary>
        internal void CompleteLoopIteration(string? loopId, AgentEventProjector projector)
        {
            if (_Context.Loops == null || string.IsNullOrEmpty(loopId))
            {
                return;
            }

            bool failed = projector.WasCancelled || (projector.LastRunCompleted == null && string.IsNullOrEmpty(projector.CapturedAssistantText));
            LoopDefinition? loop = _Context.Loops.Complete(loopId, failed);
            if (loop == null)
            {
                return;
            }

            switch (loop.Status)
            {
                case LoopStatusEnum.Scheduled:
                    string wait = loop.NextFireUtc.HasValue ? LoopCommand.FormatInterval(loop.NextFireUtc.Value - _Context.Loops.UtcNow) : "0s";
                    _Shell.WriteNotice(loop.IsSelfPaced && !string.IsNullOrEmpty(loop.LastReason)
                        ? Loc.T("tui.loops.nextIterationReason", loop.Id, wait, loop.LastReason)
                        : Loc.T("tui.loops.nextIteration", loop.Id, wait));
                    break;
                case LoopStatusEnum.Paused:
                    _Shell.WriteNotice(Loc.T("tui.loops.pausedReason", loop.Id, loop.StatusReason));
                    break;
                case LoopStatusEnum.Completed:
                    _Shell.WriteNotice(Loc.T("tui.loops.finishedReason", loop.Id, loop.StatusReason));
                    break;
                default:
                    _Shell.WriteNotice(Loc.T("tui.loops.stoppedReason", loop.Id, loop.StatusReason));
                    break;
            }
        }

        #endregion

        #region Private-Methods

        private void WriteLoopList()
        {
            if (_Context.Loops == null)
            {
                return;
            }

            IReadOnlyList<LoopDefinition> loops = _Context.Loops.List();
            if (loops.Count == 0)
            {
                _Shell.WriteNotice(Loc.T("tui.loops.empty"));
                return;
            }

            DateTime now = _Context.Loops.UtcNow;
            _Shell.WriteNotice(Loc.T("tui.loops.listHeader"));
            foreach (LoopDefinition loop in loops)
            {
                string line = "  " + LoopScheduler.Describe(loop, now);
                if (!string.IsNullOrEmpty(loop.StatusReason) && loop.Status != LoopStatusEnum.Scheduled && loop.Status != LoopStatusEnum.Running)
                {
                    line += "  (" + loop.StatusReason + ")";
                }

                _Shell.WriteNotice(line);
            }
        }

        private static string StatusLabel(LoopStatusEnum status)
        {
            switch (status)
            {
                case LoopStatusEnum.Scheduled: return Loc.T("tui.loops.statusScheduled");
                case LoopStatusEnum.Running: return Loc.T("tui.loops.statusRunning");
                case LoopStatusEnum.Paused: return Loc.T("tui.loops.statusPaused");
                case LoopStatusEnum.Completed: return Loc.T("tui.loops.statusCompleted");
                default: return Loc.T("tui.loops.statusStopped");
            }
        }

        #endregion
    }
}
