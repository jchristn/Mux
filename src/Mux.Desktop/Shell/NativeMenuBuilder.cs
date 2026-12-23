namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using Avalonia.Controls;
    using Avalonia.Input;
    using Mux.Core.Settings;
    using Mux.Core.Theming;

    /// <summary>
    /// Builds the macOS menu bar for the main window: File, Edit, View, Configure, Tools, Window, and Help menus
    /// that call the same actions as the header buttons and slash commands.
    /// </summary>
    internal sealed class NativeMenuBuilder
    {
        private readonly MainWindow _Shell;

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal NativeMenuBuilder(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        // The macOS menu bar for this window: File, Edit, View, Configure, Tools, and Help menus that call the
        // same actions as the header buttons and slash commands. The application menu (About, Settings) is set
        // by App during startup, which is when macOS reads it.
        internal void InstallNativeMenus()
        {
            NativeMenu bar = new NativeMenu();
            bar.Items.Add(NativeMenuFactory.Submenu(_Shell.L("menu.file"),
                NativeMenuFactory.Item(_Shell.L("menu.newConversation"), () => _ = _Shell.NewChatAsync(), Key.N),
                NativeMenuFactory.Item(_Shell.L("menu.commandPalette"), _Shell.WindowLauncher.OpenCommandPalette, Key.K),
                null,
                NativeMenuFactory.Item(_Shell.L("menu.deleteConversations"), () => _ = _Shell.PersistenceController.OpenBulkDeleteAsync()),
                null,
                NativeMenuFactory.Item(_Shell.L("menu.closeWindow"), _Shell.Close, Key.W)));
            bar.Items.Add(NativeMenuFactory.Submenu(_Shell.L("menu.edit"),
                NativeMenuFactory.Item(_Shell.L("menu.undoLastTurn"), () => _ = _Shell.TurnController.UndoLastTurnAsync()),
                NativeMenuFactory.Item(_Shell.L("menu.redoTurn"), () => _ = _Shell.TurnController.RedoLastUndoAsync()),
                NativeMenuFactory.Item(_Shell.L("menu.retryTurn"), () => _ = _Shell.TurnController.Rewind.RetryAsync(string.Empty)),
                null,
                NativeMenuFactory.Item(_Shell.L("menu.compactConversation"), () => _ = _Shell.TurnController.CompactCurrentAsync())));
            bar.Items.Add(NativeMenuFactory.Submenu(_Shell.L("menu.view"),
                NativeMenuFactory.Item(_Shell.L("menu.toggleSidebar"), _Shell.LayoutBuilder.ToggleSidebarCollapse, Key.B),
                null,
                NativeMenuFactory.Submenu(_Shell.L("menu.theme"), BuildThemeMenuItems()),
                null,
                NativeMenuFactory.Item(_Shell.L("menu.contextStats"), () => _ = _Shell.SlashRouter.ShowStatsAsync()),
                NativeMenuFactory.Item(_Shell.L("menu.projectInstructions"), _Shell.SlashRouter.ShowProjectInstructions)));
            bar.Items.Add(NativeMenuFactory.Submenu(_Shell.L("menu.configure"),
                NativeMenuFactory.Item(_Shell.L("menu.endpoints"), _Shell.WindowLauncher.OpenEndpointsWindow),
                NativeMenuFactory.Item(_Shell.L("menu.mcpServers"), _Shell.WindowLauncher.OpenMcpServersWindow),
                NativeMenuFactory.Item(_Shell.L("menu.prompts"), _Shell.WindowLauncher.OpenPromptsWindow),
                NativeMenuFactory.Item(_Shell.L("menu.skills"), _Shell.WindowLauncher.OpenSkillsWindow),
                NativeMenuFactory.Item(_Shell.L("menu.subagents"), _Shell.WindowLauncher.OpenSubagentsWindow),
                NativeMenuFactory.Item(_Shell.L("menu.plugins"), _Shell.WindowLauncher.OpenPluginsWindow),
                NativeMenuFactory.Item(_Shell.L("menu.searchProviders"), _Shell.WindowLauncher.OpenSearchProvidersWindow),
                NativeMenuFactory.Item(_Shell.L("menu.pricing"), _Shell.WindowLauncher.OpenPricingWindow),
                null,
                NativeMenuFactory.Item(_Shell.L("menu.setupWizard"), _Shell.WindowLauncher.OpenSetupWizard),
                NativeMenuFactory.Item(_Shell.L("menu.settings"), _Shell.WindowLauncher.OpenSettingsWindow)));
            bar.Items.Add(NativeMenuFactory.Submenu(_Shell.L("menu.tools"),
                NativeMenuFactory.Item(_Shell.L("menu.usageDashboard"), _Shell.WindowLauncher.OpenUsageWindow, Key.U, shift: true),
                NativeMenuFactory.Item(_Shell.L("menu.localServer"), _Shell.WindowLauncher.OpenLocalServerWindow),
                NativeMenuFactory.Item(_Shell.L("menu.muxCloud"), _Shell.WindowLauncher.OpenMuxCloudWindow)));
            bar.Items.Add(NativeMenuFactory.Submenu(_Shell.L("menu.window"),
                NativeMenuFactory.Item(_Shell.L("menu.minimize"), () => _Shell.WindowState = WindowState.Minimized, Key.M),
                NativeMenuFactory.Item(_Shell.L("menu.zoom"), () => _Shell.WindowState = _Shell.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized),
                null,
                NativeMenuFactory.Item(_Shell.L("menu.bringAllToFront"), () =>
                {
                    _Shell.Activate();
                    foreach (Window window in _Shell.OwnedWindows) window.Activate();
                })));
            bar.Items.Add(NativeMenuFactory.Submenu(_Shell.L("menu.help"),
                NativeMenuFactory.Item(_Shell.L("menu.commands"), _Shell.SlashRouter.ShowHelpMenu),
                NativeMenuFactory.Item(_Shell.L("menu.documentation"), () => BrowserLauncher.OpenUrl(ProductLinks.DocumentationUrl)),
                NativeMenuFactory.Item(_Shell.L("menu.changelog"), () => BrowserLauncher.OpenUrl(ProductLinks.ChangelogUrl)),
                NativeMenuFactory.Item(_Shell.L("menu.reportIssue"), () => BrowserLauncher.OpenUrl(ProductLinks.NewIssueUrl)),
                NativeMenuFactory.Item(_Shell.L("menu.discord"), () => BrowserLauncher.OpenUrl(ProductLinks.DiscordUrl)),
                null,
                NativeMenuFactory.Item(_Shell.L("menu.checkUpdates"), _Shell.WindowLauncher.CheckForUpdates),
                NativeMenuFactory.Item(_Shell.L("menu.about"), _Shell.WindowLauncher.OpenAboutWindow)));
            NativeMenu.SetMenu(_Shell, bar);
        }

        // The View > Theme menu: System, every built-in and custom palette, then the palette editor.
        private NativeMenuItemBase?[] BuildThemeMenuItems()
        {
            List<NativeMenuItemBase?> items = new List<NativeMenuItemBase?>
            {
                NativeMenuFactory.Item(_Shell.L("menu.themeSystem"), () => _Shell.ThemeController.SetThemeMode(ColorPaletteCatalog.SystemId)),
                null
            };

            List<ColorPalette> palettes = ColorPaletteCatalog.GetAll(null);
            try
            {
                palettes = ColorPaletteCatalog.GetAll(SettingsLoader.LoadSettings().CustomPalettes);
            }
            catch (Exception)
            {
                // Built-ins only.
            }

            foreach (ColorPalette palette in palettes)
            {
                string id = palette.Id;
                items.Add(NativeMenuFactory.Item(palette.Name, () => _Shell.ThemeController.SetThemeMode(id)));
            }

            items.Add(null);
            items.Add(NativeMenuFactory.Item(_Shell.L("menu.customizePalettes"), _Shell.ThemeController.OpenPaletteEditor));
            return items.ToArray();
        }
    }
}
