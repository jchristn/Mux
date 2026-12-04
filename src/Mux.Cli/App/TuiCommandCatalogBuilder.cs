namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Settings;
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

            catalog.Add(new CommandDescriptor("mux.quit", "Exit", "ctrl+q", shell.RequestQuit, "Session", new[] { "quit", "exit", "q" }));
            catalog.Add(new CommandDescriptor("mux.endpoint", "Endpoints / models", "ctrl+e", controllers.Endpoints.OpenEndpointModal, "Model", new[] { "endpoint", "endpoints", "model", "models" }));
            catalog.Add(new CommandDescriptor("mux.clear", "Clear transcript", "ctrl+l", controllers.Session.ClearTranscript, "View", new[] { "clear" }));
            catalog.Add(new CommandDescriptor("mux.sidebar.toggle", "Toggle sidebar", "ctrl+b", shell.ToggleSidebar, "View", new[] { "sidebar" }));
            catalog.Add(new CommandDescriptor("mux.save", "Save session", "ctrl+s", controllers.Session.SaveSession, "Session", new[] { "save" }));
            catalog.Add(new CommandDescriptor("mux.export", "Export session", null, controllers.Session.ExportSession, "Session", new[] { "export", "share" }));
            catalog.Add(new CommandDescriptor("mux.undo", "Undo last turn's changes", null, controllers.Session.UndoLastTurn, "Session", new[] { "undo" }));
            catalog.Add(new CommandDescriptor("mux.redo", "Redo undone changes", null, controllers.Session.RedoLastUndo, "Session", new[] { "redo" }));
            catalog.Add(new CommandDescriptor("mux.queue", "Edit queue", "ctrl+g", controllers.Turns.OpenQueueEditor, "Session", new[] { "queue", "edit queue", "pending" }));
            catalog.Add(new CommandDescriptor("mux.prompts", "Prompts", "ctrl+p", controllers.ModelSettings.OpenPromptEditor, "Model", new[] { "prompts", "prompt", "system prompt" }));
            catalog.Add(new CommandDescriptor("mux.prompt-catalog", "Operational prompts", null, controllers.ModelSettings.OpenPromptCatalog, "Model", new[] { "operational-prompts", "prompt-catalog", "catalog" }));
            catalog.Add(new CommandDescriptor("mux.mcp", "MCP servers", null, controllers.Mcp.OpenMcpModal, "Model", new[] { "mcp", "mcp-servers", "mcpservers", "servers" }));
            catalog.Add(new CommandDescriptor("mux.skills", "Skills", null, controllers.Skills.OpenSkillsModal, "Model", new[] { "skills", "skill" }, controllers.Skills.HandleSkillsArgument));
            catalog.Add(new CommandDescriptor("mux.packs", "Skill packs", null, controllers.SkillPacks.OpenPacksModal, "Model", new[] { "packs", "skill-packs" }, controllers.SkillPacks.HandlePacksArgument));
            catalog.Add(new CommandDescriptor("mux.trust", "Project skill trust", null, () => controllers.Skills.HandleTrustArgument(string.Empty), "Model", new[] { "trust" }, controllers.Skills.HandleTrustArgument));
            catalog.Add(new CommandDescriptor("mux.plan", "Plan mode", null, () => controllers.Turns.HandlePlanArgument(string.Empty), "Session", new[] { "plan" }, controllers.Turns.HandlePlanArgument));
            catalog.Add(new CommandDescriptor("mux.loop", "Repeat a prompt", null, () => controllers.Loops.HandleLoopArgument(string.Empty), "Session", new[] { "loop" }, controllers.Loops.HandleLoopArgument));
            catalog.Add(new CommandDescriptor("mux.memory", "Memory", null, () => controllers.Memory.HandleMemoryArgument(string.Empty), "Session", new[] { "memory", "memories" }, controllers.Memory.HandleMemoryArgument));
            catalog.Add(new CommandDescriptor("mux.cloud", "Mux Cloud", null, () => controllers.Cloud.HandleCloudArgument(string.Empty), "Session", new[] { "cloud" }, controllers.Cloud.HandleCloudArgument));
            catalog.Add(new CommandDescriptor("mux.worktrees", "Worktrees", null, () => controllers.Processes.HandleWorktreesArgument(string.Empty), "Session", new[] { "worktrees", "worktree" }, controllers.Processes.HandleWorktreesArgument));
            catalog.Add(new CommandDescriptor("mux.processes", "Background processes", null, () => controllers.Processes.HandleProcessesArgument(string.Empty), "Session", new[] { "processes", "ps", "procs" }, controllers.Processes.HandleProcessesArgument));
            catalog.Add(new CommandDescriptor("mux.loops", "Loops", null, () => controllers.Loops.HandleLoopsArgument(string.Empty), "Session", new[] { "loops" }, controllers.Loops.HandleLoopsArgument));
            catalog.Add(new CommandDescriptor("mux.sessions", "Sessions", null, controllers.SessionBrowser.OpenSessionBrowser, "Session", new[] { "sessions" }));
            catalog.Add(new CommandDescriptor("mux.rename", "Rename session", null, () => controllers.SessionMetadata.HandleRenameArgument(string.Empty), "Session", new[] { "rename", "title" }, controllers.SessionMetadata.HandleRenameArgument));
            catalog.Add(new CommandDescriptor("mux.cwd", "Working directory", null, controllers.SessionMetadata.ShowWorkingDirectory, "Session", new[] { "cwd", "cd", "chdir" }, controllers.SessionMetadata.ChangeWorkingDirectory));
            catalog.Add(new CommandDescriptor("mux.label", "Labels", null, controllers.SessionMetadata.ShowSessionLabels, "Session", new[] { "label", "labels" }, controllers.SessionMetadata.HandleLabelArgument));
            catalog.Add(new CommandDescriptor("mux.tag", "Tags", null, controllers.SessionMetadata.ShowSessionTags, "Session", new[] { "tag", "tags" }, controllers.SessionMetadata.HandleTagArgument));
            catalog.Add(new CommandDescriptor("mux.tasks", "Tasks", null, controllers.Turns.OpenTasksModal, "View", new[] { "tasks", "task", "todo" }));
            catalog.Add(new CommandDescriptor("mux.usage", "Usage", null, controllers.Usage.OpenUsageView, "View", new[] { "usage", "stats", "spend" }, controllers.Usage.OpenUsageViewFiltered));
            catalog.Add(new CommandDescriptor("mux.effort", "Reasoning effort", null, controllers.ModelSettings.OpenEffortSelector, "Model", new[] { "effort", "reasoning", "reasoning-effort" }));
            catalog.Add(new CommandDescriptor("mux.compact", "Compact conversation", null, controllers.Session.CompactConversation, "Session", new[] { "compact", "compress", "summarize" }));
            catalog.Add(new CommandDescriptor("mux.settings", "Settings", null, controllers.ModelSettings.OpenSettingsModal, "Model", new[] { "settings", "config", "preferences", "prefs" }));
            catalog.Add(new CommandDescriptor("mux.setup", "Setup wizard", null, controllers.Wizard.OpenSetupWizard, "Model", new[] { "setup", "wizard", "onboarding", "getting-started" }));
            catalog.Add(new CommandDescriptor("mux.theme", "Theme", null, controllers.Theme.OpenThemeSelector, "View", new[] { "theme" }));
            catalog.Add(new CommandDescriptor("mux.theme.dark", "Dark mode", null, () => controllers.Theme.ApplyThemeByName("dark", persist: true), "View", new[] { "dark" }));
            catalog.Add(new CommandDescriptor("mux.theme.light", "Light mode", null, () => controllers.Theme.ApplyThemeByName("light", persist: true), "View", new[] { "light" }));
            catalog.Add(new CommandDescriptor("mux.palette", "Color palette", null, controllers.Theme.OpenThemeSelector, "View", new[] { "palette", "palettes", "colors" }));
            catalog.Add(new CommandDescriptor("mux.mouse", "Toggle mouse capture", "f12", controllers.Theme.ToggleMouseCapture, "View", new[] { "mouse" }));
            catalog.Add(new CommandDescriptor("mux.borders", "Toggle boundary lines", null, controllers.Theme.ToggleBoundaries, "View", new[] { "borders", "boundaries", "boundary", "lines" }));
            catalog.Add(new CommandDescriptor("mux.thinking", "Toggle thinking display", null, controllers.ModelSettings.ToggleThinking, "View", new[] { "thinking", "think", "reasoning-display" }));
            catalog.Add(new CommandDescriptor("mux.menu", "Command menu", "f1", shell.OpenCommandMenu, "Help", new[] { "menu" }));
            catalog.Add(new CommandDescriptor("mux.help", "Help", null, shell.OpenCommandMenu, "Help", new[] { "help", "?" }));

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
                        "Plugin",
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
