namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Mux.Core.Jobs;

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
                _Shell.WriteNotice("Loops are not available in this shell.");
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
                _Shell.WriteNotice("⚠ " + error);
                return;
            }

            LoopDefinition loop;
            try
            {
                loop = _Context.Loops.Create(command.Prompt, command.Interval, command.MaxIterations);
            }
            catch (ArgumentException ex)
            {
                _Shell.WriteNotice("⚠ " + ex.Message.Split(" (Parameter")[0]);
                return;
            }

            string pacing = loop.IsSelfPaced
                ? "self-paced (the model schedules each next run with schedule_next, or stops)"
                : "every " + LoopCommand.FormatInterval(TimeSpan.FromSeconds(loop.IntervalSeconds!.Value));
            string capped = command.MaxIterations.HasValue && command.MaxIterations.Value > loop.MaxIterations
                ? " (lowered to the loopMaxIterations setting)"
                : string.Empty;
            _Shell.WriteNotice("✓ Loop " + loop.Id + " created: " + pacing + ", at most " + loop.MaxIterations + " iterations" + capped + ". It starts when the shell is idle. /loops lists loops; /loops cancel " + loop.Id + " stops it.");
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
                _Shell.WriteNotice("Loops are not available in this shell.");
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
                _Shell.WriteNotice("Usage: /loops [list | cancel <id|all> | pause <id> | resume <id>]");
                return;
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                _Shell.WriteNotice("⚠ Name a loop: /loops " + verb + " <id>" + (verb == "pause" || verb == "resume" ? string.Empty : " (or all)") + ".");
                return;
            }

            bool changed;
            string done;
            if ((verb == "cancel" || verb == "stop") && string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                int count = _Context.Loops.CancelAll();
                changed = count > 0;
                done = count == 1 ? "Stopped 1 loop." : "Stopped " + count + " loops.";
            }
            else
            {
                LoopDefinition? loop = _Context.Loops.Get(target);
                if (loop == null)
                {
                    _Shell.WriteNotice("⚠ No loop has the id '" + target + "'. /loops lists them.");
                    return;
                }

                switch (verb)
                {
                    case "pause":
                        changed = _Context.Loops.Pause(loop.Id);
                        done = changed ? "Paused loop " + loop.Id + "." : "Loop " + loop.Id + " is " + loop.Status.ToString().ToLowerInvariant() + " and cannot be paused now.";
                        break;
                    case "resume":
                        changed = _Context.Loops.Resume(loop.Id);
                        done = changed ? "Resumed loop " + loop.Id + "." : "Loop " + loop.Id + " is " + loop.Status.ToString().ToLowerInvariant() + ", not paused.";
                        break;
                    default:
                        changed = _Context.Loops.Cancel(loop.Id);
                        done = changed
                            ? "Stopped loop " + loop.Id + (loop.Status == LoopStatusEnum.Running ? "; the running iteration finishes first." : ".")
                            : "Loop " + loop.Id + " has already ended.";
                        break;
                }
            }

            _Shell.WriteNotice((changed ? "✓ " : "⚠ ") + done);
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
                    _Shell.WriteNotice("⚠ Loop " + started.Id + " paused: a user-prompt-submit hook blocked its prompt.");
                    _Shell.RefreshSidebar();
                    return;
                }

                _Shell.WriteNotice("↻ Loop " + started.Id + ", iteration " + started.IterationCount + " of at most " + started.MaxIterations);
                _Controllers.Turns.RunTurn(prompt);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("⚠ Loop tick failed: " + ex.Message);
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
                    _Shell.WriteNotice("↻ Loop " + loop.Id + ": next iteration in " + wait + (loop.IsSelfPaced && !string.IsNullOrEmpty(loop.LastReason) ? " (" + loop.LastReason + ")" : string.Empty) + ".");
                    break;
                case LoopStatusEnum.Paused:
                    _Shell.WriteNotice("⏸ Loop " + loop.Id + " paused: " + loop.StatusReason + ".");
                    break;
                case LoopStatusEnum.Completed:
                    _Shell.WriteNotice("✓ Loop " + loop.Id + " finished: " + loop.StatusReason + ".");
                    break;
                default:
                    _Shell.WriteNotice("■ Loop " + loop.Id + " stopped: " + loop.StatusReason + ".");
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
                _Shell.WriteNotice("No loops. Start one with /loop 5m <prompt> (fixed interval) or /loop <prompt> (self-paced).");
                return;
            }

            DateTime now = _Context.Loops.UtcNow;
            _Shell.WriteNotice("Loops (id, pacing, iterations, state, prompt):");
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

        #endregion
    }
}
