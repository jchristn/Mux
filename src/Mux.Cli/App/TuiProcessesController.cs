namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Localization;

    /// <summary>
    /// The <c>/worktrees</c> and <c>/processes</c> commands of the interactive shell.
    /// </summary>
    internal sealed class TuiProcessesController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiProcessesController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiProcessesController(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// "/worktrees [list | prune | remove &lt;name&gt; [--force] [--keep-branch]]": the git worktrees isolated subagents
        /// and jobs left behind because they changed something.
        /// </summary>
        internal void HandleWorktreesArgument(string argument)
        {
            _ = HandleWorktreesAsync(argument ?? string.Empty);
        }

        /// <summary>
        /// Handles <c>/processes</c>: lists background processes or stops one.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void HandleProcessesArgument(string argument)
        {
            if (_Context.Processes == null)
            {
                _Shell.WriteNotice(Loc.T("tui.processes.unavailable"));
                return;
            }

            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string target = parts.Length > 1 ? parts[1] : string.Empty;
            switch (verb)
            {
                case "list":
                    WriteProcessList();
                    return;
                case "clear":
                    int removed = _Context.Processes.RemoveExited();
                    _Shell.WriteNotice(removed == 0 ? Loc.T("tui.processes.noExited") : Loc.Plural("tui.processes.cleared", removed));
                    return;
                case "stop":
                case "kill":
                case "output":
                case "tail":
                    break;
                default:
                    _Shell.WriteNotice(Loc.T("tui.processes.usage"));
                    return;
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                _Shell.WriteNotice(Loc.T(verb == "stop" || verb == "kill" ? "tui.processes.nameProcessOrAll" : "tui.processes.nameProcess", verb));
                return;
            }

            if ((verb == "stop" || verb == "kill") && string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                int stopped = _Context.Processes.StopAll();
                _Shell.WriteNotice(stopped == 0 ? Loc.T("tui.processes.noRunning") : Loc.Plural("tui.processes.stoppedAll", stopped));
                return;
            }

            Mux.Core.Processes.BackgroundProcessInfo? info = _Context.Processes.Get(target);
            if (info == null)
            {
                _Shell.WriteNotice(Loc.T("tui.processes.notFound", target));
                return;
            }

            if (verb == "output" || verb == "tail")
            {
                string tail = _Context.Processes.Tail(info.Id, 4000) ?? string.Empty;
                _Shell.WriteNotice(Loc.T("tui.processes.outputHeader", info.Id, info.Command));
                _Shell.WriteNotice(string.IsNullOrWhiteSpace(tail) ? Loc.T("tui.processes.noOutput") : tail.TrimEnd());
                return;
            }

            if (!info.Running)
            {
                _Shell.WriteNotice(info.ExitCode.HasValue
                    ? Loc.T("tui.processes.alreadyExitedCode", info.Id, info.ExitCode.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    : Loc.T("tui.processes.alreadyExited", info.Id));
                return;
            }

            _ = StopProcessAsync(info.Id);
        }

        /// <summary>
        /// Builds the sidebar lines describing running background processes.
        /// </summary>
        /// <returns>The lines; empty when there are none.</returns>
        internal List<string> BuildProcessLines()
        {
            List<string> lines = new List<string>();
            if (_Context.Processes == null)
            {
                return lines;
            }

            foreach (Mux.Core.Processes.BackgroundProcessInfo info in _Context.Processes.List())
            {
                lines.Add(SidebarView.FormatProcessLine(info));
            }

            return lines;
        }

        #endregion

        #region Private-Methods

        private async Task HandleWorktreesAsync(string argument)
        {
            string[] parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            Mux.Core.Worktrees.WorktreeManager manager = new Mux.Core.Worktrees.WorktreeManager();
            try
            {
                switch (verb)
                {
                    case "list":
                        IReadOnlyList<Mux.Core.Worktrees.WorktreeInfo> worktrees = await manager.ListAsync(_Context.HookWorkingDirectory, _Shell.ShutdownToken).ConfigureAwait(false);
                        if (worktrees.Count == 0)
                        {
                            _Shell.WriteNotice(Loc.T("tui.processes.noWorktrees"));
                            return;
                        }

                        _Shell.WriteNotice(Loc.T("tui.processes.worktreesHeader"));
                        foreach (Mux.Core.Worktrees.WorktreeInfo info in worktrees)
                        {
                            _Shell.WriteNotice("  " + Mux.Cli.Commands.WorktreeCommand.Describe(info));
                        }

                        _Shell.WriteNotice(Loc.T("tui.processes.worktreesHint"));
                        return;
                    case "prune":
                        IReadOnlyList<string> pruned = await manager.PruneAsync(_Context.HookWorkingDirectory, _Shell.ShutdownToken).ConfigureAwait(false);
                        _Shell.WriteNotice(pruned.Count == 0 ? Loc.T("tui.processes.nothingToPrune") : Loc.T("tui.processes.pruned", LocaleFormatters.FormatList(pruned, Loc.Current)));
                        return;
                    case "remove":
                    case "rm":
                        string target = parts.Length > 1 && !parts[1].StartsWith("--", StringComparison.Ordinal) ? parts[1] : string.Empty;
                        if (target.Length == 0)
                        {
                            _Shell.WriteNotice(Loc.T("tui.processes.nameWorktree"));
                            return;
                        }

                        bool force = Array.IndexOf(parts, "--force") >= 0;
                        bool keepBranch = Array.IndexOf(parts, "--keep-branch") >= 0;
                        Mux.Core.Worktrees.WorktreeInfo removed = await manager.RemoveAsync(_Context.HookWorkingDirectory, target, force, keepBranch, _Shell.ShutdownToken).ConfigureAwait(false);
                        _Shell.WriteNotice(Loc.T(keepBranch ? "tui.processes.removedWorktreeKeptBranch" : "tui.processes.removedWorktree", removed.Name, removed.Branch));
                        return;
                    default:
                        _Shell.WriteNotice(Loc.T("tui.processes.worktreesUsage"));
                        return;
                }
            }
            catch (InvalidOperationException ex)
            {
                _Shell.WriteNotice(Loc.T("tui.presentation.warning", ex.Message));
            }
        }

        private async Task StopProcessAsync(string id)
        {
            try
            {
                Mux.Core.Processes.BackgroundProcessOutput output = await _Context.Processes!.StopAsync(id, _Shell.ShutdownToken).ConfigureAwait(false);
                _Shell.WriteNotice(output.ExitCode.HasValue
                    ? Loc.T("tui.processes.stoppedExit", id, output.ExitCode.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    : Loc.T("tui.processes.stopped", id));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.processes.stopFailed", id, ex.Message));
            }
        }

        private void WriteProcessList()
        {
            IReadOnlyList<Mux.Core.Processes.BackgroundProcessInfo> processes = _Context.Processes!.List();
            if (processes.Count == 0)
            {
                _Shell.WriteNotice(Loc.T("tui.processes.empty"));
                return;
            }

            _Shell.WriteNotice(Loc.T("tui.processes.listHeader"));
            foreach (Mux.Core.Processes.BackgroundProcessInfo info in processes)
            {
                string state = info.Running
                    ? Loc.T("tui.processes.stateRunning")
                    : (info.StoppedByUser ? Loc.T("tui.processes.stateStopped") : Loc.T("tui.processes.stateExited", info.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"));
                string label = string.IsNullOrEmpty(info.Name) ? string.Empty : " [" + info.Name + "]";
                _Shell.WriteNotice(Loc.T("tui.processes.listRow", info.Id, state, info.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), TuiPresentation.Truncate(info.Command, 70), label));
            }

            _Shell.WriteNotice(Loc.T("tui.processes.listHint"));
        }

        #endregion
    }
}
