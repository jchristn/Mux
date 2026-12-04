namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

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
                _Shell.WriteNotice("Background processes are not available in this shell.");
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
                    _Shell.WriteNotice(removed == 0 ? "No exited processes to clear." : "✓ Cleared " + removed + (removed == 1 ? " exited process." : " exited processes."));
                    return;
                case "stop":
                case "kill":
                case "output":
                case "tail":
                    break;
                default:
                    _Shell.WriteNotice("Usage: /processes [list | output <id> | stop <id|all> | clear]");
                    return;
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                _Shell.WriteNotice("⚠ Name a process: /processes " + verb + " <id>" + (verb == "stop" || verb == "kill" ? " (or all)" : string.Empty) + ".");
                return;
            }

            if ((verb == "stop" || verb == "kill") && string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                int stopped = _Context.Processes.StopAll();
                _Shell.WriteNotice(stopped == 0 ? "No running processes." : "✓ Stopped " + stopped + (stopped == 1 ? " process." : " processes."));
                return;
            }

            Mux.Core.Processes.BackgroundProcessInfo? info = _Context.Processes.Get(target);
            if (info == null)
            {
                _Shell.WriteNotice("⚠ No background process has the id '" + target + "'. /processes lists them.");
                return;
            }

            if (verb == "output" || verb == "tail")
            {
                string tail = _Context.Processes.Tail(info.Id, 4000) ?? string.Empty;
                _Shell.WriteNotice("── " + info.Id + " " + info.Command + " (last output) ──");
                _Shell.WriteNotice(string.IsNullOrWhiteSpace(tail) ? "(no output yet)" : tail.TrimEnd());
                return;
            }

            if (!info.Running)
            {
                _Shell.WriteNotice("Process " + info.Id + " already exited" + (info.ExitCode.HasValue ? " with code " + info.ExitCode.Value : string.Empty) + ".");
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
                            _Shell.WriteNotice("No mux worktrees. Isolated subagents and jobs leave one only when they changed something.");
                            return;
                        }

                        _Shell.WriteNotice("Worktrees (name, branch, state, path):");
                        foreach (Mux.Core.Worktrees.WorktreeInfo info in worktrees)
                        {
                            _Shell.WriteNotice("  " + Mux.Cli.Commands.WorktreeCommand.Describe(info));
                        }

                        _Shell.WriteNotice("Merge a branch with git merge <branch>; /worktrees remove <name> discards one; /worktrees prune removes the unchanged ones.");
                        return;
                    case "prune":
                        IReadOnlyList<string> pruned = await manager.PruneAsync(_Context.HookWorkingDirectory, _Shell.ShutdownToken).ConfigureAwait(false);
                        _Shell.WriteNotice(pruned.Count == 0 ? "Nothing to prune." : "✓ Pruned " + string.Join(", ", pruned) + ".");
                        return;
                    case "remove":
                    case "rm":
                        string target = parts.Length > 1 && !parts[1].StartsWith("--", StringComparison.Ordinal) ? parts[1] : string.Empty;
                        if (target.Length == 0)
                        {
                            _Shell.WriteNotice("⚠ Name a worktree: /worktrees remove <name> [--force] [--keep-branch].");
                            return;
                        }

                        bool force = Array.IndexOf(parts, "--force") >= 0;
                        bool keepBranch = Array.IndexOf(parts, "--keep-branch") >= 0;
                        Mux.Core.Worktrees.WorktreeInfo removed = await manager.RemoveAsync(_Context.HookWorkingDirectory, target, force, keepBranch, _Shell.ShutdownToken).ConfigureAwait(false);
                        _Shell.WriteNotice("✓ Removed worktree " + removed.Name + (keepBranch ? " (kept branch " + removed.Branch + ")." : " and branch " + removed.Branch + "."));
                        return;
                    default:
                        _Shell.WriteNotice("Usage: /worktrees [list | prune | remove <name> [--force] [--keep-branch]]");
                        return;
                }
            }
            catch (InvalidOperationException ex)
            {
                _Shell.WriteNotice("⚠ " + ex.Message);
            }
        }

        private async Task StopProcessAsync(string id)
        {
            try
            {
                Mux.Core.Processes.BackgroundProcessOutput output = await _Context.Processes!.StopAsync(id, _Shell.ShutdownToken).ConfigureAwait(false);
                _Shell.WriteNotice("✓ Stopped " + id + (output.ExitCode.HasValue ? " (exit " + output.ExitCode.Value + ")" : string.Empty) + ".");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("⚠ Could not stop " + id + ": " + ex.Message);
            }
        }

        private void WriteProcessList()
        {
            IReadOnlyList<Mux.Core.Processes.BackgroundProcessInfo> processes = _Context.Processes!.List();
            if (processes.Count == 0)
            {
                _Shell.WriteNotice("No background processes. The model starts them with process_start (dev servers, watchers, docker compose up).");
                return;
            }

            _Shell.WriteNotice("Background processes (id, state, pid, command):");
            foreach (Mux.Core.Processes.BackgroundProcessInfo info in processes)
            {
                string state = info.Running
                    ? "running"
                    : (info.StoppedByUser ? "stopped" : "exited " + (info.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"));
                string label = string.IsNullOrEmpty(info.Name) ? string.Empty : " [" + info.Name + "]";
                _Shell.WriteNotice("  " + info.Id + "  " + state + "  pid " + info.ProcessId + "  " + TuiPresentation.Truncate(info.Command, 70) + label);
            }

            _Shell.WriteNotice("/processes output <id> shows recent output; /processes stop <id|all> stops; /processes clear removes exited ones.");
        }

        #endregion
    }
}
