namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Setup;
    using Mux.Desktop.Services;
    using Mux.Desktop.Views;

    /// <summary>
    /// Opens the secondary windows and dialogs owned by the main window (settings, usage, endpoints, MCP, prompts,
    /// skills, subagents, pricing, search, plugins, keybindings, About, the command palette), the startup splash,
    /// and the first-run setup wizard.
    /// </summary>
    internal sealed class WindowLauncher
    {
        private readonly MainWindow _Shell;
        private bool _SetupChecked;

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal WindowLauncher(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal async void OpenCommandPalette()
        {
            List<PaletteCommand> commands = new List<PaletteCommand>
            {
                new PaletteCommand(_Shell.L("main.palette.newConversation"), _Shell.L("main.palette.newConversation.desc"), () => _ = _Shell.NewChatAsync()),
                new PaletteCommand(_Shell.L("main.palette.setup"), _Shell.L("main.palette.setup.desc"), OpenSetupWizard),
                new PaletteCommand(_Shell.L("main.palette.usage"), _Shell.L("main.palette.usage.desc"), OpenUsageWindow),
                new PaletteCommand(_Shell.L("main.palette.endpoints"), _Shell.L("main.palette.endpoints.desc"), OpenEndpointsWindow),
                new PaletteCommand(_Shell.L("main.palette.mcp"), _Shell.L("main.palette.mcp.desc"), OpenMcpServersWindow),
                new PaletteCommand(_Shell.L("main.palette.prompts"), _Shell.L("main.palette.prompts.desc"), OpenPromptsWindow),
                new PaletteCommand(_Shell.L("main.palette.skills"), _Shell.L("main.palette.skills.desc"), OpenSkillsWindow),
                new PaletteCommand(_Shell.L("main.palette.subagents"), _Shell.L("main.palette.subagents.desc"), OpenSubagentsWindow),
                new PaletteCommand(_Shell.L("main.palette.pricing"), _Shell.L("main.palette.pricing.desc"), OpenPricingWindow),
                new PaletteCommand(_Shell.L("main.palette.search"), _Shell.L("main.palette.search.desc"), OpenSearchProvidersWindow),
                new PaletteCommand(_Shell.L("main.palette.plugins"), _Shell.L("main.palette.plugins.desc"), OpenPluginsWindow),
                new PaletteCommand(_Shell.L("main.palette.localServer"), _Shell.L("main.palette.localServer.desc"), OpenLocalServerWindow),
                new PaletteCommand(_Shell.L("main.palette.muxCloud"), _Shell.L("main.palette.muxCloud.desc"), OpenMuxCloudWindow),
                new PaletteCommand(_Shell.L("main.palette.keybindings"), _Shell.L("main.palette.keybindings.desc"), OpenKeybindingsWindow),
                new PaletteCommand(_Shell.L("main.palette.permissions"), _Shell.L("main.palette.permissions.desc"), OpenApprovalRulesWindow),
                new PaletteCommand(_Shell.L("main.palette.routing"), _Shell.L("main.palette.routing.desc"), OpenRoutingWindow),
                new PaletteCommand(_Shell.L("main.palette.undo"), _Shell.L("main.palette.undo.desc"), () => _ = _Shell.TurnController.UndoLastTurnAsync()),
                new PaletteCommand(_Shell.L("main.palette.redo"), _Shell.L("main.palette.redo.desc"), () => _ = _Shell.TurnController.RedoLastUndoAsync()),
                new PaletteCommand(_Shell.L("main.palette.retry"), _Shell.L("main.palette.retry.desc"), () => _ = _Shell.TurnController.Rewind.RetryAsync(string.Empty)),
                new PaletteCommand(_Shell.L("main.palette.reasoning"), _Shell.L("main.palette.reasoning.desc"), _Shell.ModelController.OpenEffortPicker),
                new PaletteCommand(_Shell.L("main.palette.settings"), _Shell.L("main.palette.settings.desc"), OpenSettingsWindow),
                new PaletteCommand(_Shell.L("main.palette.checkUpdates"), _Shell.L("main.palette.checkUpdates.desc"), CheckForUpdates),
                new PaletteCommand(_Shell.L("main.palette.about"), _Shell.L("main.palette.about.desc"), OpenAboutWindow)
            };

            Action? chosen = await new CommandPaletteWindow(commands).ShowDialog<Action?>(_Shell);
            chosen?.Invoke();
        }

        internal void ShowStartupSplash()
        {
            AboutWindow splash;
            try
            {
                splash = new AboutWindow(_Shell.Localization, TimeSpan.FromSeconds(2.5));
            }
            catch (Exception)
            {
                _ = MaybeRunSetupWizardAsync();
                return;
            }

            splash.Closed += (object? sender, EventArgs args) =>
            {
                _Shell.LayoutBuilder.Composer?.Focus();
                _ = MaybeRunSetupWizardAsync();
            };
            splash.Show(_Shell);
        }

        // Shows the first-run setup wizard automatically when SetupState says it is needed. Runs at most once
        // per window. Best-effort: any failure to read state simply skips the auto-prompt (the command palette
        // still offers it manually).
        private async Task MaybeRunSetupWizardAsync()
        {
            if (_SetupChecked)
            {
                return;
            }

            _SetupChecked = true;

            bool needsSetup;
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                needsSetup = Mux.Core.Setup.SetupState.NeedsSetup(SettingsLoader.LoadEndpoints(), settings.SetupCompleted);
            }
            catch (Exception)
            {
                // A settings/endpoints read failure must not block startup; the wizard stays available manually.
                return;
            }

            if (needsSetup)
            {
                await RunSetupWizardAsync();
            }
        }

        // Opens the first-run setup wizard on demand (command palette). Guides the user through defining an
        // endpoint, checking connectivity, and starting their first message. Safe to call at any time.
        internal void OpenSetupWizard()
        {
            _ = RunSetupWizardAsync();
        }

        // Runs the guided wizard modally, then (if an endpoint was created) refreshes the model picker and
        // focuses the composer so the user can send a first prompt immediately.
        private async Task RunSetupWizardAsync()
        {
            SetupWizardWindow wizard = new SetupWizardWindow();
            await wizard.ShowDialog(_Shell);

            if (wizard.EndpointCreated)
            {
                _Shell.ModelController.PopulateModelPicker();
                _Shell.LayoutBuilder.Composer?.Focus();
            }
        }

        internal void OpenSettingsWindow()
        {
            _ = new SettingsWindow(_Shell.ThemeController.SetThemeMode, _Shell.ThemeController.ThemeMode).ShowDialog(_Shell);
        }

        internal void OpenUsageWindow()
        {
            if (_Shell.UsageQuery == null)
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.telemetryDisabledAnalytics"), isError: false);
                return;
            }

            _ = OpenUsageWindowAsync();
        }

        private async Task OpenUsageWindowAsync()
        {
            Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                IReadOnlyList<ThreadSummary> threads = await _Shell.ThreadService.ListAsync(CancellationToken.None);
                foreach (ThreadSummary thread in threads)
                {
                    titles[thread.Id] = _Shell.DisplayTitle(thread.Title);
                }
            }
            catch (Exception)
            {
                // Fall back to raw session ids if the thread list cannot be read.
            }

            string? Resolve(string? sessionId)
            {
                return sessionId != null && titles.TryGetValue(sessionId, out string? title) ? title : null;
            }

            new UsageDashboardWindow(new UsageAnalyticsService(_Shell.UsageQuery!, true), Resolve, titles).Show(_Shell);
        }

        internal void OpenEndpointsWindow()
        {
            EndpointsWindow window = new EndpointsWindow(_Shell.ModelController.PopulateModelPicker, endpoint => _Shell.ModelController.UseEndpoint(endpoint.Name));
            _Shell.ConfigWatch.Track(window);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenMcpServersWindow()
        {
            McpServersWindow window = new McpServersWindow(null);
            _Shell.ConfigWatch.Track(window, "mcpServers", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenPromptsWindow()
        {
            PromptsWindow window = new PromptsWindow(null);
            _Shell.ConfigWatch.Track(window, "prompts", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenLocalServerWindow()
        {
            _ = new LocalServerWindow().ShowDialog(_Shell);
        }

        internal void OpenMuxCloudWindow()
        {
            _ = new MuxCloudWindow().ShowDialog(_Shell);
        }

        internal void OpenSkillsWindow()
        {
            _ = new SkillsWindow().ShowDialog(_Shell);
        }

        internal void OpenSubagentsWindow()
        {
            SubagentsWindow window = new SubagentsWindow();
            _Shell.ConfigWatch.Track(window, "subagents", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenPricingWindow()
        {
            PricingWindow window = new PricingWindow();
            _Shell.ConfigWatch.Track(window, "pricing", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenSearchProvidersWindow()
        {
            SearchProvidersWindow window = new SearchProvidersWindow();
            _Shell.ConfigWatch.Track(window, "settings", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenPluginsWindow()
        {
            PluginsWindow window = new PluginsWindow();
            _Shell.ConfigWatch.Track(window, "hooks", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal async void OpenKeybindingsWindow()
        {
            KeybindingsWindow window = new KeybindingsWindow();
            _Shell.ConfigWatch.Track(window, "keybindings", window.ReloadFromDisk);
            await window.ShowDialog(_Shell);

            // Pick up any rebinds the editor persisted so new chords dispatch without a restart.
            _Shell.ReloadKeybindings();
        }

        internal void OpenApprovalRulesWindow()
        {
            ApprovalRulesWindow window = new ApprovalRulesWindow();
            _Shell.ConfigWatch.Track(window, "settings", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenRoutingWindow()
        {
            RoutingWindow window = new RoutingWindow();
            _Shell.ConfigWatch.Track(window, "routing", window.ReloadFromDisk);
            _Shell.ConfigWatch.Track(window, "settings", window.ReloadFromDisk);
            _ = window.ShowDialog(_Shell);
        }

        internal void OpenAboutWindow()
        {
            _ = new AboutWindow(_Shell.Localization).ShowDialog(_Shell);
        }

        // Help, Check for Updates: checks the release feed now and offers the release page. The desktop app never
        // installs; the page (or the dialog) says how this copy updates.
        internal void CheckForUpdates()
        {
            _ = CheckForUpdatesAsync();
        }

        private async Task CheckForUpdatesAsync()
        {
            try
            {
                UpdateCheckResult result = await UpdateNotifier.ForCurrentProcess().CheckNowAsync(CancellationToken.None).ConfigureAwait(true);
                UpdatePrompt prompt = UpdatePrompt.For(result, _Shell.Localization);
                string button = prompt.Url != null ? _Shell.L("update.openRelease") : _Shell.L("main.ok");
                bool confirmed = await new ConfirmDialog(prompt.Title, prompt.Message, button, destructive: false).ShowDialog<bool>(_Shell).ConfigureAwait(true);
                if (confirmed && prompt.Url != null) BrowserLauncher.OpenUrl(prompt.Url);
            }
            catch (Exception ex)
            {
                await new ConfirmDialog(_Shell.L("update.failedTitle"), ex.Message, _Shell.L("main.ok"), destructive: false).ShowDialog<bool>(_Shell).ConfigureAwait(true);
            }
        }
    }
}
