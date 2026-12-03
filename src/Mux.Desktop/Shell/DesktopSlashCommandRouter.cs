namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Prompting;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Telemetry;
    using Mux.Desktop.Conversation;
    using Mux.Desktop.Views;

    /// <summary>
    /// Dispatches composer slash commands (<c>/cwd</c>, <c>/memory</c>, <c>/worktrees</c>, <c>/processes</c>,
    /// <c>/trust</c>, <c>/plan</c>, skills, and the window-opening commands) and renders the help card and stats.
    /// </summary>
    internal sealed class DesktopSlashCommandRouter
    {
        private readonly MainWindow _Shell;

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal DesktopSlashCommandRouter(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        // "/plan" toggles plan mode; "/plan off" leaves it and restores normal approvals; "/plan <prompt>" enters it
        // and sends the prompt.
        private void HandlePlanSlash(string argument)
        {
            string trimmed = (argument ?? string.Empty).Trim();
            if (string.Equals(trimmed, "off", StringComparison.OrdinalIgnoreCase))
            {
                _Shell.TurnController.PlanMode = false;
                _Shell.TurnController.AutoApprove = false;
            }
            else if (trimmed.Length == 0)
            {
                _Shell.TurnController.PlanMode = !_Shell.TurnController.PlanMode;
            }
            else
            {
                _Shell.TurnController.PlanMode = true;
            }

            _Shell.ComposerController.UpdateModeIndicator();
            _Shell.Renderer.AddNotice(_Shell.TurnController.PlanMode
                ? "Plan mode on: turns explore read-only and end with a plan for you to approve. /plan again to leave."
                : "Plan mode off" + (_Shell.TurnController.AutoApprove ? "; edits are auto-approved." : "."), isError: false);
            if (_Shell.TurnController.PlanMode && trimmed.Length > 0 && !string.Equals(trimmed, "on", StringComparison.OrdinalIgnoreCase))
            {
                _Shell.LayoutBuilder.Composer.Text = trimmed;
                _ = _Shell.TurnController.SendAsync();
            }
        }

        internal void HandleSlashCommand(string input)
        {
            string trimmedInput = input.Trim();
            string command = trimmedInput;
            string argument = string.Empty;
            int space = command.IndexOfAny(new[] { ' ', '\t' });
            if (space > 0)
            {
                argument = trimmedInput.Substring(space + 1).Trim();
                command = command.Substring(0, space);
            }

            command = command.ToLowerInvariant();

            switch (command)
            {
                case "/cwd":
                case "/cd":
                case "/chdir":
                    ChangeWorkingDirectory(argument);
                    break;
                case "/clear":
                    _Shell.TabsController.Transcript.Children.Clear();
                    _Shell.Renderer.UpdateEmptyState();
                    break;
                case "/context":
                case "/stats":
                    _ = ShowStatsAsync();
                    break;
                case "/usage":
                    _Shell.WindowLauncher.OpenUsageWindow();
                    break;
                case "/endpoint":
                    if (argument.Length == 0) _Shell.WindowLauncher.OpenEndpointsWindow();
                    else _Shell.ModelController.SelectEndpointCommand(argument);
                    break;
                case "/endpoints":
                case "/models":
                case "/model":
                    _Shell.WindowLauncher.OpenEndpointsWindow();
                    break;
                case "/mcp":
                case "/mcps":
                    _Shell.WindowLauncher.OpenMcpServersWindow();
                    break;
                case "/prompt":
                case "/prompts":
                    _Shell.WindowLauncher.OpenPromptsWindow();
                    break;
                case "/skill":
                case "/skills":
                    _Shell.WindowLauncher.OpenSkillsWindow();
                    break;
                case "/subagent":
                case "/subagents":
                case "/agents":
                    _Shell.WindowLauncher.OpenSubagentsWindow();
                    break;
                case "/commands":
                case "/palette":
                    _Shell.WindowLauncher.OpenCommandPalette();
                    break;
                case "/pricing":
                    _Shell.WindowLauncher.OpenPricingWindow();
                    break;
                case "/search":
                case "/websearch":
                    _Shell.WindowLauncher.OpenSearchProvidersWindow();
                    break;
                case "/plugin":
                case "/plugins":
                case "/hooks":
                    _Shell.WindowLauncher.OpenPluginsWindow();
                    break;
                case "/keys":
                case "/keybindings":
                case "/shortcuts":
                    _Shell.WindowLauncher.OpenKeybindingsWindow();
                    break;
                case "/undo":
                    _ = _Shell.TurnController.UndoLastTurnAsync();
                    break;
                case "/redo":
                    _ = _Shell.TurnController.RedoLastUndoAsync();
                    break;
                case "/effort":
                    _Shell.ModelController.OpenEffortPicker();
                    break;
                case "/compact":
                    _ = _Shell.TurnController.CompactCurrentAsync();
                    break;
                case "/new":
                    _ = _Shell.NewChatAsync();
                    break;
                case "/label":
                case "/labels":
                    _ = _Shell.PersistenceController.HandleLabelSlashAsync(argument);
                    break;
                case "/tag":
                case "/tags":
                    _ = _Shell.PersistenceController.HandleTagSlashAsync(argument);
                    break;
                case "/help":
                case "/?":
                case "/menu":
                    ShowHelpMenu();
                    break;
                case "/trust":
                    HandleTrustSlash(argument);
                    break;
                case "/instructions":
                    ShowProjectInstructions();
                    break;
                case "/memory":
                case "/memories":
                    HandleMemorySlash(argument);
                    break;
                case "/plan":
                    HandlePlanSlash(argument);
                    break;
                case "/worktrees":
                    _ = HandleWorktreesSlashAsync(argument);
                    break;
                case "/processes":
                case "/ps":
                    _ = HandleProcessesSlashAsync(argument);
                    break;
                default:
                    if (TryInvokeSkill(trimmedInput))
                    {
                        break;
                    }

                    _Shell.Renderer.AddNotice(_Shell.L("main.unknownCommand") + command, isError: false);
                    ShowHelpMenu();
                    break;
            }
        }

        // "/<skill> args": expand a user-invocable skill into its instructions and send it as the next turn.
        // Built-in commands above always win over a skill with the same name.
        private bool TryInvokeSkill(string input)
        {
            if (_Shell.Skills == null || !SkillInvocationExpander.TryParse(input, out string name, out string arguments))
            {
                return false;
            }

            if (!_Shell.Skills.TryGetSkill(name, _Shell.TabsController.Runner.WorkingDirectory, out Skill skill) || !skill.Manifest.UserInvocable)
            {
                return false;
            }

            SkillInvocation invocation = SkillInvocationExpander.Expand(skill, arguments);
            _Shell.Renderer.AddNotice(arguments.Length > 0 ? $"Running skill /{name} {arguments}" : $"Running skill /{name}", isError: false);
            _Shell.LayoutBuilder.Composer.Text = invocation.Prompt;
            _ = _Shell.TurnController.SendAsync();
            return true;
        }

        // "/trust [all|playbooks|ignore|reset]": record or report the trust decision for the current
        // conversation's project, which gates the project's checked-in skills that carry commands.
        private void HandleTrustSlash(string argument)
        {
            if (_Shell.Skills == null)
            {
                _Shell.Renderer.AddNotice("Skills are disabled (settings.json: skillsEnabled).", isError: false);
                return;
            }

            string workingDirectory = _Shell.TabsController.Runner.WorkingDirectory;
            string root = SkillRuntime.ResolveProjectRoot(workingDirectory) ?? workingDirectory;
            if (string.IsNullOrWhiteSpace(argument))
            {
                SkillCatalogView? view = _Shell.Skills.GetView(workingDirectory);
                string level = view == null ? "unknown" : ProjectTrustStore.ToWireName(view.TrustLevel);
                _Shell.Renderer.AddNotice($"Project skill trust for {root}: {level}. Use /trust all, /trust playbooks, /trust ignore, or /trust reset.", isError: false);
                return;
            }

            if (!ProjectTrustStore.TryParseLevel(argument, out ProjectTrustLevelEnum parsedLevel))
            {
                _Shell.Renderer.AddNotice($"Unknown trust level '{argument}'. Use all, playbooks, ignore, or reset.", isError: true);
                return;
            }

            try
            {
                string recorded = _Shell.Skills.SetProjectTrust(workingDirectory, parsedLevel);
                _Shell.Renderer.AddNotice($"Project skill trust for {recorded} set to {ProjectTrustStore.ToWireName(parsedLevel)}.", isError: false);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                _Shell.Renderer.AddNotice("Could not record trust: " + ex.Message, isError: true);
            }
        }

        // "/memory [list|show <name>|delete <name>|clear [global] [--yes]]": persistent memories for this conversation's
        // project and the global scope. Editing happens in the Skills-style editor of the memory file on disk.
        private void HandleMemorySlash(string argument)
        {
            if (!SettingsLoader.LoadSettings().MemoryEnabled)
            {
                _Shell.Renderer.AddNotice("Memory is turned off (settings.json: memoryEnabled).", isError: false);
                return;
            }

            Mux.Core.Memory.MemoryStore store = Mux.Core.Memory.MemoryStore.FromConfigDirectory();
            string workingDirectory = _Shell.TabsController.Runner.WorkingDirectory;
            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string rest = parts.Length > 1 ? parts[1] : string.Empty;
            try
            {
                if (verb == "list")
                {
                    List<Mux.Core.Memory.MemoryEntry> entries = store.ListAll(workingDirectory);
                    if (entries.Count == 0)
                    {
                        _Shell.Renderer.AddNotice("No memories yet. Start a message with # to remember a line (#global for every project).", isError: false);
                        return;
                    }

                    System.Text.StringBuilder text = new System.Text.StringBuilder("Memories (" + entries.Count + "):");
                    foreach (Mux.Core.Memory.MemoryEntry entry in entries)
                    {
                        text.Append("\n[").Append(entry.Scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "global" : "project").Append("] ").Append(entry.Slug).Append(": ").Append(entry.Description);
                    }

                    text.Append("\n/memory show|delete <name>; /memory clear [global] --yes. Files: ").Append(store.RootDirectory);
                    _Shell.Renderer.AddNotice(text.ToString(), isError: false);
                    return;
                }

                if (verb == "clear")
                {
                    Mux.Core.Memory.MemoryScopeEnum scope = rest.IndexOf("global", StringComparison.OrdinalIgnoreCase) >= 0 ? Mux.Core.Memory.MemoryScopeEnum.Global : Mux.Core.Memory.MemoryScopeEnum.Project;
                    int count = store.List(scope, workingDirectory).Count;
                    if (rest.IndexOf("--yes", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        _Shell.Renderer.AddNotice("This deletes " + count + " memories. Confirm with /memory clear " + (scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "global " : string.Empty) + "--yes", isError: false);
                        return;
                    }

                    _Shell.Renderer.AddNotice("Cleared " + store.Clear(scope, workingDirectory) + " memories.", isError: false);
                    return;
                }

                if ((verb == "show" || verb == "delete") && !string.IsNullOrWhiteSpace(rest))
                {
                    Mux.Core.Memory.MemoryEntry? found = store.Get(rest, null, workingDirectory);
                    if (found == null)
                    {
                        _Shell.Renderer.AddNotice("No memory named '" + rest + "'.", isError: true);
                        return;
                    }

                    if (verb == "show")
                    {
                        _Shell.Renderer.AddNotice(found.Slug + ": " + found.Description + (string.Equals(found.Content, found.Description, StringComparison.Ordinal) ? string.Empty : "\n" + found.Content) + "\nFile: " + found.FilePath, isError: false);
                        return;
                    }

                    store.Delete(found.Slug, found.Scope, workingDirectory);
                    _Shell.Renderer.AddNotice("Deleted memory '" + found.Slug + "'.", isError: false);
                    return;
                }

                _Shell.Renderer.AddNotice("Usage: /memory [list | show <name> | delete <name> | clear [global] --yes]. Start a message with # to remember a line.", isError: true);
            }
            catch (Exception ex)
            {
                _Shell.Renderer.AddNotice("Memory error: " + ex.Message, isError: true);
            }
        }

        // "/worktrees [list|prune|remove <name> [--force] [--keep-branch]]": the isolated git worktrees mux keeps for
        // subagents and jobs in the current conversation's repository.
        private async System.Threading.Tasks.Task HandleWorktreesSlashAsync(string argument)
        {
            Mux.Core.Worktrees.WorktreeManager manager = new Mux.Core.Worktrees.WorktreeManager();
            string workingDirectory = _Shell.TabsController.Runner.WorkingDirectory;
            List<string> words = new List<string>((argument ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            string verb = words.Count > 0 ? words[0].ToLowerInvariant() : "list";
            try
            {
                switch (verb)
                {
                    case "list":
                        IReadOnlyList<Mux.Core.Worktrees.WorktreeInfo> worktrees = await manager.ListAsync(workingDirectory, CancellationToken.None);
                        if (worktrees.Count == 0)
                        {
                            _Shell.Renderer.AddNotice("No isolated worktrees. Subagents with isolation \"worktree\" create them.", isError: false);
                            return;
                        }

                        System.Text.StringBuilder text = new System.Text.StringBuilder("Isolated worktrees:");
                        foreach (Mux.Core.Worktrees.WorktreeInfo info in worktrees)
                        {
                            string state = !info.Exists ? "folder missing" : (info.Dirty ? "uncommitted changes" : (info.CommitsAhead > 0 ? info.CommitsAhead + " commit(s)" : "no changes"));
                            text.Append('\n').Append(info.Name).Append("  ").Append(info.Branch).Append("  ").Append(state);
                        }

                        text.Append("\n/worktrees prune removes unchanged ones; /worktrees remove <name> [--force] [--keep-branch] removes one.");
                        _Shell.Renderer.AddNotice(text.ToString(), isError: false);
                        return;
                    case "prune":
                        IReadOnlyList<string> pruned = await manager.PruneAsync(workingDirectory, CancellationToken.None);
                        _Shell.Renderer.AddNotice(pruned.Count == 0 ? "Nothing to prune." : "Pruned " + string.Join(", ", pruned) + ".", isError: false);
                        return;
                    case "remove":
                        string? name = words.Find(w => !w.StartsWith("--", StringComparison.Ordinal) && !string.Equals(w, "remove", StringComparison.OrdinalIgnoreCase));
                        if (string.IsNullOrWhiteSpace(name))
                        {
                            _Shell.Renderer.AddNotice("Usage: /worktrees remove <name> [--force] [--keep-branch]", isError: true);
                            return;
                        }

                        Mux.Core.Worktrees.WorktreeInfo removed = await manager.RemoveAsync(workingDirectory, name, words.Contains("--force"), words.Contains("--keep-branch"), CancellationToken.None);
                        _Shell.Renderer.AddNotice("Removed worktree " + removed.Name + ".", isError: false);
                        return;
                    default:
                        _Shell.Renderer.AddNotice("Usage: /worktrees [list | prune | remove <name> [--force] [--keep-branch]]", isError: true);
                        return;
                }
            }
            catch (InvalidOperationException ex)
            {
                _Shell.Renderer.AddNotice(ex.Message, isError: true);
            }
        }

        // "/processes [list|output <id>|stop <id|all>|clear]": the background processes the model started.
        private async System.Threading.Tasks.Task HandleProcessesSlashAsync(string argument)
        {
            Mux.Core.Processes.BackgroundProcessRegistry registry = _Shell.EnsureProcessRegistry();
            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string target = parts.Length > 1 ? parts[1] : string.Empty;
            if (verb == "list")
            {
                IReadOnlyList<Mux.Core.Processes.BackgroundProcessInfo> processes = registry.List();
                if (processes.Count == 0)
                {
                    _Shell.Renderer.AddNotice("No background processes. The model starts them with process_start (dev servers, watchers, docker compose up).", isError: false);
                    return;
                }

                System.Text.StringBuilder text = new System.Text.StringBuilder("Background processes:");
                foreach (Mux.Core.Processes.BackgroundProcessInfo info in processes)
                {
                    string state = info.Running ? "running" : (info.StoppedByUser ? "stopped" : "exited " + (info.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"));
                    text.Append('\n').Append(info.Id).Append("  ").Append(state).Append("  pid ").Append(info.ProcessId).Append("  ").Append(info.Command);
                }

                text.Append("\n/processes output <id> shows recent output; /processes stop <id|all> stops; /processes clear removes exited ones.");
                _Shell.Renderer.AddNotice(text.ToString(), isError: false);
                return;
            }

            if (verb == "clear")
            {
                _Shell.Renderer.AddNotice("Cleared " + registry.RemoveExited() + " exited process(es).", isError: false);
                return;
            }

            if ((verb != "stop" && verb != "output") || string.IsNullOrWhiteSpace(target))
            {
                _Shell.Renderer.AddNotice("Usage: /processes [list | output <id> | stop <id|all> | clear]", isError: true);
                return;
            }

            if (verb == "stop" && string.Equals(target, "all", StringComparison.OrdinalIgnoreCase))
            {
                _Shell.Renderer.AddNotice("Stopped " + registry.StopAll() + " process(es).", isError: false);
                return;
            }

            Mux.Core.Processes.BackgroundProcessInfo? found = registry.Get(target);
            if (found == null)
            {
                _Shell.Renderer.AddNotice("No background process has the id '" + target + "'.", isError: true);
                return;
            }

            if (verb == "output")
            {
                string tail = registry.Tail(found.Id, 4000) ?? string.Empty;
                _Shell.Renderer.AddNotice(found.Id + " " + found.Command + "\n" + (string.IsNullOrWhiteSpace(tail) ? "(no output yet)" : tail.TrimEnd()), isError: false);
                return;
            }

            try
            {
                Mux.Core.Processes.BackgroundProcessOutput output = await registry.StopAsync(found.Id, CancellationToken.None);
                _Shell.Renderer.AddNotice("Stopped " + found.Id + (output.ExitCode.HasValue ? " (exit " + output.ExitCode.Value + ")" : string.Empty) + ".", isError: false);
            }
            catch (Exception ex)
            {
                _Shell.Renderer.AddNotice("Could not stop " + found.Id + ": " + ex.Message, isError: true);
            }
        }

        // "/instructions": list the project instruction files (MUX.md, AGENTS.md, CLAUDE.md) that the next turn
        // will load for the current working directory, and any project skills waiting on a trust decision.
        internal void ShowProjectInstructions()
        {
            string workingDirectory = _Shell.TabsController.Runner.WorkingDirectory;
            ProjectInstructions instructions =
                ProjectInstructionsLoader.LoadForSettings(SettingsLoader.LoadSettings(), workingDirectory);
            if (instructions.Sources.Count == 0)
            {
                _Shell.Renderer.AddNotice("No project instruction files (MUX.md, AGENTS.md, CLAUDE.md) apply to " + workingDirectory + ".", isError: false);
            }
            else
            {
                string suffix = instructions.Truncated ? " (over projectInstructionsMaxBytes; outer files skipped or cut)" : string.Empty;
                _Shell.Renderer.AddNotice("Project instructions: " + string.Join(", ", instructions.Sources) + suffix, isError: false);
            }

            SkillCatalogView? view = _Shell.Skills?.GetView(workingDirectory);
            if (view != null && view.BlockedCount > 0 && view.TrustLevel == ProjectTrustLevelEnum.Unknown)
            {
                _Shell.Renderer.AddNotice($"This project ships {view.BlockedCount} skill(s) with runnable commands. They stay blocked until you decide: /trust all, /trust playbooks, or /trust ignore.", isError: false);
            }
        }

        // /cwd [path]: report or change the working directory the current conversation's agent runs in.
        private void ChangeWorkingDirectory(string argument)
        {
            AgentLoopTurnRunner runner = _Shell.TabsController.Runner;

            if (string.IsNullOrWhiteSpace(argument))
            {
                _Shell.Renderer.AddNotice("Working directory: " + runner.WorkingDirectory, isError: false);
                return;
            }

            Mux.Core.Utility.WorkingDirectoryResolution resolution =
                Mux.Core.Utility.WorkingDirectoryResolver.Resolve(runner.WorkingDirectory, argument);
            if (!resolution.Ok)
            {
                _Shell.Renderer.AddNotice(resolution.Error, isError: true);
                return;
            }

            runner.WorkingDirectory = resolution.Path;

            // Re-probe git for the new directory so undo/redo target its work tree (or disable them when it is
            // not a repository). The previous directory's checkpoint history is intentionally dropped.
            _Shell.TurnController.Checkpoints = null;
            _Shell.TurnController.CheckpointProbe = null;
            _ = _Shell.TurnController.EnsureCheckpointManagerAsync();

            // Persist now so the change survives a reopen (it is also stamped onto the snapshot each turn).
            if (_Shell.TabsController.Ctx != null)
            {
                _ = _Shell.PersistenceController.PersistCurrentAsync(_Shell.TabsController.Ctx);
            }

            _Shell.Renderer.AddNotice("Working directory changed to " + resolution.Path, isError: false);
            ShowProjectInstructions();
        }

        internal async Task ShowStatsAsync()
        {
            if (_Shell.UsageQuery == null)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.telemetryDisabledStats"), isError: false);
                return;
            }

            if (string.IsNullOrEmpty(_Shell.TabsController.CurrentThreadId))
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.openConvForStats"), isError: false);
                return;
            }

            try
            {
                UsageSummary summary = await _Shell.UsageQuery.GetSummaryAsync(new UsageFilter { SessionId = _Shell.TabsController.CurrentThreadId }, CancellationToken.None);
                new StatsWindow(summary.Metrics, CountUserTurns(), _Shell.ModelController.SelectedContextWindow(), _Shell.TabsController.LastEstimatedTokens).Show(_Shell);
            }
            catch (Exception ex)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.statsLoadFailed") + ex.Message, isError: true);
            }
        }

        internal void ShowHelpMenu()
        {
            StackPanel card = new StackPanel { Spacing = 4 };
            // Every row's command column shares one width, sized to the longest command, so nothing is cut off.
            Grid.SetIsSharedSizeScope(card, true);
            card.Children.Add(new TextBlock { Text = _Shell.L("main.quickCommands"), FontWeight = FontWeight.SemiBold, Foreground = _Shell.ActiveTheme.Text });
            card.Children.Add(CommandRow("/clear", _Shell.L("main.help.clear")));
            card.Children.Add(CommandRow("/context", _Shell.L("main.help.context")));
            card.Children.Add(CommandRow("/compact", _Shell.L("main.help.compact")));
            card.Children.Add(CommandRow("/undo", _Shell.L("main.help.undo")));
            card.Children.Add(CommandRow("/redo", _Shell.L("main.help.redo")));
            card.Children.Add(CommandRow("/usage", _Shell.L("main.help.usage")));
            card.Children.Add(CommandRow("/endpoints", _Shell.L("main.help.endpoints")));
            card.Children.Add(CommandRow("/mcp", _Shell.L("main.help.mcp")));
            card.Children.Add(CommandRow("/prompt", _Shell.L("main.help.prompt")));
            card.Children.Add(CommandRow("/skills", _Shell.L("main.help.skills")));
            card.Children.Add(CommandRow("/subagents", _Shell.L("main.help.subagents")));
            card.Children.Add(CommandRow("/pricing", _Shell.L("main.help.pricing")));
            card.Children.Add(CommandRow("/search", _Shell.L("main.help.search")));
            card.Children.Add(CommandRow("/plugins", _Shell.L("main.help.plugins")));
            card.Children.Add(CommandRow("/keys", _Shell.L("main.help.keys")));
            card.Children.Add(CommandRow("/effort", _Shell.L("main.help.effort")));
            card.Children.Add(CommandRow("/cwd <path>", "Show or change the working directory"));
            card.Children.Add(CommandRow("/instructions", "List the project instruction files the agent loads"));
            card.Children.Add(CommandRow("/plan [prompt|off]", "Plan mode: explore read-only, then approve a plan before anything changes"));
            card.Children.Add(CommandRow("/processes", "List, inspect, or stop background processes the agent started"));
            card.Children.Add(CommandRow("/worktrees", "List, prune, or remove isolated git worktrees"));
            card.Children.Add(CommandRow("/memory", "List, show, or delete memories; start a message with # to remember a line"));
            card.Children.Add(CommandRow("/trust <level>", "Trust this project's skills: all, playbooks, ignore, reset"));
            card.Children.Add(CommandRow("/<skill> <args>", "Run a skill by name"));
            card.Children.Add(CommandRow("/label <text>", _Shell.L("main.help.labels")));
            card.Children.Add(CommandRow("/tag <key: value>", _Shell.L("main.help.tags")));
            card.Children.Add(CommandRow("/commands", _Shell.L("main.help.commands")));
            card.Children.Add(CommandRow("/new", _Shell.L("main.help.new")));
            card.Children.Add(CommandRow("/help", _Shell.L("main.help.help")));

            _Shell.TabsController.Transcript.Children.Add(new Border
            {
                Background = _Shell.ActiveTheme.SurfaceAlt,
                BorderBrush = _Shell.ActiveTheme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 60, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = card
            });
            _Shell.Renderer.ScrollTranscriptToEnd();
            _Shell.Renderer.UpdateEmptyState();
        }

        private Control CommandRow(string command, string description)
        {
            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "HelpCommand" });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock commandText = new TextBlock { Text = command, MinWidth = 90, Margin = new Thickness(0, 0, 14, 0), Foreground = _Shell.ActiveTheme.Accent, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            TextBlock descriptionText = new TextBlock { Text = description, Foreground = _Shell.ActiveTheme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(commandText, 0);
            Grid.SetColumn(descriptionText, 1);
            content.Children.Add(commandText);
            content.Children.Add(descriptionText);

            Button button = new Button
            {
                Content = content,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(4)
            };
            button.Click += (sender, args) =>
            {
                // A command that needs an argument ("/cwd <path>") is put in the composer to finish, not run as is.
                int placeholder = command.IndexOf(" <", StringComparison.Ordinal);
                if (placeholder > 0)
                {
                    _Shell.LayoutBuilder.Composer.Text = command.Substring(0, placeholder) + " ";
                    _Shell.LayoutBuilder.Composer.CaretIndex = _Shell.LayoutBuilder.Composer.Text.Length;
                    _Shell.LayoutBuilder.Composer.Focus();
                    return;
                }

                HandleSlashCommand(command);
            };
            return button;
        }

        private int CountUserTurns()
        {
            if (_Shell.TabsController.Conversation == null)
            {
                return 0;
            }

            int count = 0;
            foreach (ConversationMessage message in _Shell.TabsController.Conversation.History)
            {
                if (message.Role == RoleEnum.User)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
