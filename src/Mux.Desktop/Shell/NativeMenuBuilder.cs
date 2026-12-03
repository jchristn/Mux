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
            bar.Items.Add(NativeMenuFactory.Submenu("File",
                NativeMenuFactory.Item("New Conversation", () => _ = _Shell.NewChatAsync(), Key.N),
                NativeMenuFactory.Item("Command Palette…", _Shell.WindowLauncher.OpenCommandPalette, Key.K),
                null,
                NativeMenuFactory.Item("Delete Conversations…", () => _ = _Shell.PersistenceController.OpenBulkDeleteAsync()),
                null,
                NativeMenuFactory.Item("Close Window", _Shell.Close, Key.W)));
            bar.Items.Add(NativeMenuFactory.Submenu("Edit",
                NativeMenuFactory.Item("Undo Last Turn", () => _ = _Shell.TurnController.UndoLastTurnAsync()),
                NativeMenuFactory.Item("Redo Turn", () => _ = _Shell.TurnController.RedoLastUndoAsync()),
                null,
                NativeMenuFactory.Item("Compact Conversation", () => _ = _Shell.TurnController.CompactCurrentAsync())));
            bar.Items.Add(NativeMenuFactory.Submenu("View",
                NativeMenuFactory.Item("Toggle Sidebar", _Shell.LayoutBuilder.ToggleSidebarCollapse, Key.B),
                null,
                NativeMenuFactory.Submenu("Theme", BuildThemeMenuItems()),
                null,
                NativeMenuFactory.Item("Context and Stats", () => _ = _Shell.SlashRouter.ShowStatsAsync()),
                NativeMenuFactory.Item("Project Instructions", _Shell.SlashRouter.ShowProjectInstructions)));
            bar.Items.Add(NativeMenuFactory.Submenu("Configure",
                NativeMenuFactory.Item("Endpoints…", _Shell.WindowLauncher.OpenEndpointsWindow),
                NativeMenuFactory.Item("MCP Servers…", _Shell.WindowLauncher.OpenMcpServersWindow),
                NativeMenuFactory.Item("Prompts…", _Shell.WindowLauncher.OpenPromptsWindow),
                NativeMenuFactory.Item("Skills…", _Shell.WindowLauncher.OpenSkillsWindow),
                NativeMenuFactory.Item("Subagents…", _Shell.WindowLauncher.OpenSubagentsWindow),
                NativeMenuFactory.Item("Plugins and Hooks…", _Shell.WindowLauncher.OpenPluginsWindow),
                NativeMenuFactory.Item("Web Search Providers…", _Shell.WindowLauncher.OpenSearchProvidersWindow),
                NativeMenuFactory.Item("Pricing…", _Shell.WindowLauncher.OpenPricingWindow),
                null,
                NativeMenuFactory.Item("Setup Wizard…", _Shell.WindowLauncher.OpenSetupWizard),
                NativeMenuFactory.Item("Settings…", _Shell.WindowLauncher.OpenSettingsWindow)));
            bar.Items.Add(NativeMenuFactory.Submenu("Tools",
                NativeMenuFactory.Item("Usage Dashboard", _Shell.WindowLauncher.OpenUsageWindow, Key.U, shift: true),
                NativeMenuFactory.Item("Local Server…", _Shell.WindowLauncher.OpenLocalServerWindow),
                NativeMenuFactory.Item("Mux Cloud…", _Shell.WindowLauncher.OpenMuxCloudWindow)));
            bar.Items.Add(NativeMenuFactory.Submenu("Window",
                NativeMenuFactory.Item("Minimize", () => _Shell.WindowState = WindowState.Minimized, Key.M),
                NativeMenuFactory.Item("Zoom", () => _Shell.WindowState = _Shell.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized),
                null,
                NativeMenuFactory.Item("Bring All to Front", () =>
                {
                    _Shell.Activate();
                    foreach (Window window in _Shell.OwnedWindows) window.Activate();
                })));
            bar.Items.Add(NativeMenuFactory.Submenu("Help",
                NativeMenuFactory.Item("Commands", _Shell.SlashRouter.ShowHelpMenu),
                NativeMenuFactory.Item("Documentation", () => BrowserLauncher.OpenUrl("https://github.com/jchristn/Mux#readme")),
                NativeMenuFactory.Item("Report an Issue…", () => BrowserLauncher.OpenUrl("https://github.com/jchristn/Mux/issues/new")),
                null,
                NativeMenuFactory.Item("About mux", _Shell.WindowLauncher.OpenAboutWindow)));
            NativeMenu.SetMenu(_Shell, bar);
        }

        // The View > Theme menu: System, every built-in and custom palette, then the palette editor.
        private NativeMenuItemBase?[] BuildThemeMenuItems()
        {
            List<NativeMenuItemBase?> items = new List<NativeMenuItemBase?>
            {
                NativeMenuFactory.Item("System", () => _Shell.ThemeController.SetThemeMode(ColorPaletteCatalog.SystemId)),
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
            items.Add(NativeMenuFactory.Item("Customize Palettes…", _Shell.ThemeController.OpenPaletteEditor));
            return items.ToArray();
        }
    }
}
