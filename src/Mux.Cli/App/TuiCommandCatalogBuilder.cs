namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Settings;
    using Mux.Localization;
    using TUIKit.Input;

    /// <summary>
    /// Registers the interactive shell's commands on its <see cref="MuxCommandCatalog"/> and loads the user's
    /// keybinding overrides.
    /// </summary>
    internal static class TuiCommandCatalogBuilder
    {
        #region Internal-Members

        /// <summary>
        /// Registers every built-in command, then the plugin registry's custom commands, on the catalog.
        /// </summary>
        /// <param name="catalog">The catalog to fill. Must not be null.</param>
        /// <param name="shell">The shell, for the commands it handles itself. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators that handle the other commands. Must not be null.</param>
        /// <param name="pluginRegistry">The plugin registry supplying custom commands, or null for none.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="catalog"/>, <paramref name="shell"/>, or <paramref name="controllers"/> is null.</exception>
        internal static void Register(MuxCommandCatalog catalog, ITuiShell shell, TuiControllers controllers, Mux.Core.Plugins.PluginRegistry? pluginRegistry)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (shell == null) throw new ArgumentNullException(nameof(shell));
            if (controllers == null) throw new ArgumentNullException(nameof(controllers));

            catalog.Add(new CommandDescriptor("mux.quit", Loc.T("tui.commands.quit"), "ctrl+q", shell.RequestQuit, Loc.T("tui.commands.groupSession"), new[] { "quit", "exit", "q" }));
            catalog.Add(new CommandDescriptor("mux.endpoint", Loc.T("tui.commands.endpoint"), "ctrl+e", controllers.Endpoints.OpenEndpointModal, Loc.T("tui.commands.groupModel"), new[] { "endpoint", "endpoints", "model", "models" }));
            catalog.Add(new CommandDescriptor("mux.clear", Loc.T("tui.commands.clear"), "ctrl+l", controllers.Session.ClearTranscript, Loc.T("tui.commands.groupView"), new[] { "clear" }));
            catalog.Add(new CommandDescriptor("mux.sidebar.toggle", Loc.T("tui.commands.sidebarToggle"), "ctrl+b", shell.ToggleSidebar, Loc.T("tui.commands.groupView"), new[] { "sidebar" }));
            catalog.Add(new CommandDescriptor("mux.save", Loc.T("tui.commands.save"), "ctrl+s", controllers.Session.SaveSession, Loc.T("tui.commands.groupSession"), new[] { "save" }));
            catalog.Add(new CommandDescriptor("mux.export", Loc.T("tui.commands.export"), null, controllers.Session.ExportSession, Loc.T("tui.commands.groupSession"), new[] { "export", "share" }));
            catalog.Add(new CommandDescriptor("mux.undo", Loc.T("tui.commands.undo"), null, controllers.Session.UndoLastTurn, Loc.T("tui.commands.groupSession"), new[] { "undo" }, controllers.Session.HandleUndoArgument));
            catalog.Add(new CommandDescriptor("mux.retry", Loc.T("tui.commands.retry"), null, () => controllers.Session.Retry(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "retry" }, controllers.Session.Retry));
            catalog.Add(new CommandDescriptor("mux.redo", Loc.T("tui.commands.redo"), null, controllers.Session.RedoLastUndo, Loc.T("tui.commands.groupSession"), new[] { "redo" }));
            catalog.Add(new CommandDescriptor(TuiSteerKey.CommandId, Loc.T("tui.commands.steer"), TuiSteerKey.DefaultChord, controllers.Turns.Steering.SendComposerText, Loc.T("tui.commands.groupSession"), new[] { "steer", "now" }, controllers.Turns.Steering.SteerOrRun));
            catalog.Add(new CommandDescriptor("mux.queue", Loc.T("tui.commands.queue"), "ctrl+g", controllers.Turns.OpenQueueEditor, Loc.T("tui.commands.groupSession"), new[] { "queue", "edit queue", "pending" }));
            catalog.Add(new CommandDescriptor("mux.prompts", Loc.T("tui.commands.prompts"), "ctrl+p", controllers.ModelSettings.OpenPromptEditor, Loc.T("tui.commands.groupModel"), new[] { "prompts", "prompt", "system prompt" }));
            catalog.Add(new CommandDescriptor("mux.prompt-catalog", Loc.T("tui.commands.promptCatalog"), null, controllers.ModelSettings.OpenPromptCatalog, Loc.T("tui.commands.groupModel"), new[] { "operational-prompts", "prompt-catalog", "catalog" }));
            catalog.Add(new CommandDescriptor("mux.mcp", Loc.T("tui.commands.mcp"), null, controllers.Mcp.OpenMcpModal, Loc.T("tui.commands.groupModel"), new[] { "mcp", "mcp-servers", "mcpservers", "servers" }));
            catalog.Add(new CommandDescriptor("mux.skills", Loc.T("tui.commands.skills"), null, controllers.Skills.OpenSkillsModal, Loc.T("tui.commands.groupModel"), new[] { "skills", "skill" }, controllers.Skills.HandleSkillsArgument));
            catalog.Add(new CommandDescriptor("mux.packs", Loc.T("tui.commands.packs"), null, controllers.SkillPacks.OpenPacksModal, Loc.T("tui.commands.groupModel"), new[] { "packs", "skill-packs" }, controllers.SkillPacks.HandlePacksArgument));
            catalog.Add(new CommandDescriptor("mux.trust", Loc.T("tui.commands.trust"), null, () => controllers.Skills.HandleTrustArgument(string.Empty), Loc.T("tui.commands.groupModel"), new[] { "trust" }, controllers.Skills.HandleTrustArgument));
            catalog.Add(new CommandDescriptor("mux.plan", Loc.T("tui.commands.plan"), null, () => controllers.Turns.HandlePlanArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "plan" }, controllers.Turns.HandlePlanArgument));
            catalog.Add(new CommandDescriptor("mux.loop", Loc.T("tui.commands.loop"), null, () => controllers.Loops.HandleLoopArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "loop" }, controllers.Loops.HandleLoopArgument));
            TuiPermissionsCommands permissions = new TuiPermissionsCommands(shell);
            catalog.Add(new CommandDescriptor("mux.permissions", Loc.T("tui.commands.permissions"), null, () => permissions.Handle(string.Empty), Loc.T("tui.commands.groupModel"), new[] { "permissions", "approval-rules" }, permissions.Handle));
            TuiRoutingCommands routing = new TuiRoutingCommands(shell);
            _ = routing.RefreshAsync();
            catalog.Add(new CommandDescriptor("mux.routing", Loc.T("routing.cmd.title"), null, () => routing.Handle(string.Empty), Loc.T("tui.commands.groupModel"), new[] { "routing" }, routing.Handle));
            catalog.Add(new CommandDescriptor("mux.memory", Loc.T("tui.commands.memory"), null, () => controllers.Memory.HandleMemoryArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "memory", "memories" }, controllers.Memory.HandleMemoryArgument));
            catalog.Add(new CommandDescriptor("mux.cloud", Loc.T("tui.commands.cloud"), null, () => controllers.Cloud.HandleCloudArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "cloud" }, controllers.Cloud.HandleCloudArgument));
            catalog.Add(new CommandDescriptor("mux.worktrees", Loc.T("tui.commands.worktrees"), null, () => controllers.Processes.HandleWorktreesArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "worktrees", "worktree" }, controllers.Processes.HandleWorktreesArgument));
            catalog.Add(new CommandDescriptor("mux.processes", Loc.T("tui.commands.processes"), null, () => controllers.Processes.HandleProcessesArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "processes", "ps", "procs" }, controllers.Processes.HandleProcessesArgument));
            catalog.Add(new CommandDescriptor("mux.loops", Loc.T("tui.commands.loops"), null, () => controllers.Loops.HandleLoopsArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "loops" }, controllers.Loops.HandleLoopsArgument));
            catalog.Add(new CommandDescriptor("mux.sessions", Loc.T("tui.commands.sessions"), null, controllers.SessionBrowser.OpenSessionBrowser, Loc.T("tui.commands.groupSession"), new[] { "sessions" }));
            catalog.Add(new CommandDescriptor("mux.rename", Loc.T("tui.commands.rename"), null, () => controllers.SessionMetadata.HandleRenameArgument(string.Empty), Loc.T("tui.commands.groupSession"), new[] { "rename", "title" }, controllers.SessionMetadata.HandleRenameArgument));
            catalog.Add(new CommandDescriptor("mux.cwd", Loc.T("tui.commands.cwd"), null, controllers.SessionMetadata.ShowWorkingDirectory, Loc.T("tui.commands.groupSession"), new[] { "cwd", "cd", "chdir" }, controllers.SessionMetadata.ChangeWorkingDirectory));
            catalog.Add(new CommandDescriptor("mux.label", Loc.T("tui.commands.label"), null, controllers.SessionMetadata.ShowSessionLabels, Loc.T("tui.commands.groupSession"), new[] { "label", "labels" }, controllers.SessionMetadata.HandleLabelArgument));
            catalog.Add(new CommandDescriptor("mux.tag", Loc.T("tui.commands.tag"), null, controllers.SessionMetadata.ShowSessionTags, Loc.T("tui.commands.groupSession"), new[] { "tag", "tags" }, controllers.SessionMetadata.HandleTagArgument));
            catalog.Add(new CommandDescriptor("mux.tasks", Loc.T("tui.commands.tasks"), null, controllers.Turns.OpenTasksModal, Loc.T("tui.commands.groupView"), new[] { "tasks", "task", "todo" }));
            catalog.Add(new CommandDescriptor("mux.usage", Loc.T("tui.commands.usage"), null, controllers.Usage.OpenUsageView, Loc.T("tui.commands.groupView"), new[] { "usage", "stats", "spend" }, controllers.Usage.OpenUsageViewFiltered));
            TuiPricingCommands pricing = new TuiPricingCommands(shell);
            catalog.Add(new CommandDescriptor("mux.pricing", Loc.T("tui.commands.pricing"), null, () => pricing.Run(string.Empty), Loc.T("tui.commands.groupView"), new[] { "pricing", "prices" }, pricing.Run));
            catalog.Add(new CommandDescriptor("mux.effort", Loc.T("tui.commands.effort"), null, controllers.ModelSettings.OpenEffortSelector, Loc.T("tui.commands.groupModel"), new[] { "effort", "reasoning", "reasoning-effort" }));
            catalog.Add(new CommandDescriptor("mux.compact", Loc.T("tui.commands.compact"), null, controllers.Session.CompactConversation, Loc.T("tui.commands.groupSession"), new[] { "compact", "compress", "summarize" }));
            catalog.Add(new CommandDescriptor("mux.settings", Loc.T("tui.commands.settings"), null, controllers.ModelSettings.OpenSettingsModal, Loc.T("tui.commands.groupModel"), new[] { "settings", "config", "preferences", "prefs" }));
            catalog.Add(new CommandDescriptor("mux.setup", Loc.T("tui.commands.setup"), null, controllers.Wizard.OpenSetupWizard, Loc.T("tui.commands.groupModel"), new[] { "setup", "wizard", "onboarding", "getting-started" }));
            catalog.Add(new CommandDescriptor("mux.theme", Loc.T("tui.commands.theme"), null, controllers.Theme.OpenThemeSelector, Loc.T("tui.commands.groupView"), new[] { "theme" }));
            catalog.Add(new CommandDescriptor("mux.theme.dark", Loc.T("tui.commands.themeDark"), null, () => controllers.Theme.ApplyThemeByName("dark", persist: true), Loc.T("tui.commands.groupView"), new[] { "dark" }));
            catalog.Add(new CommandDescriptor("mux.theme.light", Loc.T("tui.commands.themeLight"), null, () => controllers.Theme.ApplyThemeByName("light", persist: true), Loc.T("tui.commands.groupView"), new[] { "light" }));
            catalog.Add(new CommandDescriptor("mux.palette", Loc.T("tui.commands.palette"), null, controllers.Theme.OpenThemeSelector, Loc.T("tui.commands.groupView"), new[] { "palette", "palettes", "colors" }));
            catalog.Add(new CommandDescriptor("mux.mouse", Loc.T("tui.commands.mouse"), "f12", controllers.Theme.ToggleMouseCapture, Loc.T("tui.commands.groupView"), new[] { "mouse" }));
            catalog.Add(new CommandDescriptor("mux.borders", Loc.T("tui.commands.borders"), null, controllers.Theme.ToggleBoundaries, Loc.T("tui.commands.groupView"), new[] { "borders", "boundaries", "boundary", "lines" }));
            catalog.Add(new CommandDescriptor("mux.thinking", Loc.T("tui.commands.thinking"), null, controllers.ModelSettings.ToggleThinking, Loc.T("tui.commands.groupView"), new[] { "thinking", "think", "reasoning-display" }));
            catalog.Add(new CommandDescriptor("mux.menu", Loc.T("tui.commands.menu"), "f1", shell.OpenCommandMenu, Loc.T("tui.commands.groupHelp"), new[] { "menu" }));
            catalog.Add(new CommandDescriptor("mux.help", Loc.T("tui.commands.help"), null, shell.OpenCommandMenu, Loc.T("tui.commands.groupHelp"), new[] { "help", "?" }));

            // Register user-authored custom commands (~/.mux/hooks.json) as slash commands on the same
            // catalog, so /<name> runs the external command out-of-process and surfaces its output.
            if (pluginRegistry != null)
            {
                foreach (Mux.Core.Plugins.CustomCommandDefinition custom in pluginRegistry.Commands)
                {
                    Mux.Core.Plugins.CustomCommandDefinition captured = custom;
                    string commandTitle = string.IsNullOrWhiteSpace(captured.Description) ? ("/" + captured.Name) : captured.Description;
                    catalog.Add(new CommandDescriptor(
                        "plugin." + captured.Name,
                        commandTitle,
                        null,
                        () => controllers.Hooks.RunCustomCommand(captured),
                        Loc.T("tui.commands.groupPlugin"),
                        new[] { captured.Name }));
                }
            }
        }

        /// <summary>
        /// Loads user keybinding overrides and drops any whose chord cannot be parsed, so a typo in
        /// keybindings.json disables that one binding rather than crashing startup. A null/empty chord is a
        /// valid "unbind" instruction and is kept.
        /// </summary>
        /// <returns>The validated override map (command id to chord, or null to unbind).</returns>
        internal static Dictionary<string, string?> LoadValidatedKeybindingOverrides()
        {
            Dictionary<string, string?> raw = SettingsLoader.LoadKeybindings();
            Dictionary<string, string?> valid = new Dictionary<string, string?>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, string?> entry in raw)
            {
                if (string.IsNullOrWhiteSpace(entry.Value))
                {
                    // An explicit unbind.
                    valid[entry.Key] = null;
                    continue;
                }

                try
                {
                    KeyChord.Parse(entry.Value);
                    valid[entry.Key] = entry.Value;
                }
                catch (Exception)
                {
                    // Unparseable chord: skip this override, leaving the command's built-in chord intact.
                }
            }

            return valid;
        }

        #endregion
    }
}
