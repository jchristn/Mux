namespace Mux.Agent
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Reflection;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Controls.ApplicationLifetimes;
    using Avalonia.Platform;
    using Avalonia.Themes.Fluent;
    using Mux.Core.Cloud;
    using Mux.Core.Settings;
    using Mux.Core.Setup;
    using Mux.Core.Startup;

    /// <summary>
    /// The Avalonia application for the mux tray agent. Its only surface is the system-tray icon, whose menu
    /// (<see cref="AgentMenu.Tray(string, CloudStatus, UpdateCheckResult)"/>) opens each mux front end, Mux Cloud, Settings, and Help, over a background
    /// <see cref="AgentHost"/> that runs the local REST server.
    /// </summary>
    public sealed class App : Application
    {
        private AgentHost? _Host;

        /// <summary>
        /// The host <see cref="Program.Main"/> started before the UI, or null to have the app start its own.
        /// </summary>
        internal static AgentHost? SharedHost { get; set; }

        private TrayIcon? _Tray;
        private NativeMenuItem? _CloudItem;
        private UpdateWatcher? _UpdateWatcher;
        private UpdateCheckResult? _Update;

        /// <summary>
        /// Initialize application-level styles.
        /// </summary>
        public override void Initialize()
        {
            // The name macOS shows in the menu bar and app switcher while an agent window is open.
            Name = "mux agent";
            Styles.Add(new FluentTheme());

            // The macOS application menu must be installed before Avalonia creates its default one.
            if (OperatingSystem.IsMacOS())
            {
                NativeMenu.SetMenu(this, Render(AgentMenu.Application()));
            }
        }

        /// <summary>
        /// Complete framework initialization: start the host and build the tray.
        /// </summary>
        public override void OnFrameworkInitializationCompleted()
        {
            // Program.Main starts the host before the UI, so the server runs even when the tray icon cannot.
            _Host = SharedHost;
            if (_Host == null)
            {
                _Host = new AgentHost();
                try
                {
                    _Host.Start();
                }
                catch (Exception)
                {
                    // The tray stays up even if the server fails to bind; the server line says so.
                }
            }

            BuildTray();
            WatchForUpdates();
            base.OnFrameworkInitializationCompleted();
        }

        private void BuildTray()
        {
            // AgentMenu (Mux.Core) defines the entries so they are tested without Avalonia; this only renders them.
            bool running = _Host != null && _Host.IsRunning;
            NativeMenu menu = Render(AgentMenu.Tray(running ? _Host!.BaseUrl : null, _Host?.Cloud?.Status));

            // The Mux Cloud item shows the tunnel state; keep its header current.
            if (_Host?.Cloud != null)
            {
                _Host.Cloud.StatusChanged += status => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (_CloudItem != null) _CloudItem.Header = AgentMenu.CloudHeader(status);
                });
            }

            _Tray = new TrayIcon();
            _Tray.ToolTipText = string.IsNullOrEmpty(_Host?.BaseUrl) ? "mux agent" : "mux: " + _Host!.BaseUrl;
            _Tray.Icon = LoadIcon();
            _Tray.Menu = menu;

            // macOS menu-bar icons are template images: drawn from the glyph's alpha in the menu bar's own color,
            // so the "M" reads correctly on light and dark menu bars.
            if (OperatingSystem.IsMacOS())
            {
                MacOSProperties.SetIsTemplateIcon(_Tray, true);
            }
            _Tray.IsVisible = true;

            // Register the icon with the application. A TrayIcon that is only constructed is never added to the
            // macOS status bar; Avalonia creates the platform status item for icons attached here.
            TrayIcon.SetIcons(this, new TrayIcons { _Tray });

            // Keep the tray glyph readable when the OS switches between light and dark: dark icon on a light
            // taskbar, white icon on a dark taskbar.
            IPlatformSettings? platformSettings = CurrentPlatformSettings;
            if (platformSettings != null)
            {
                platformSettings.ColorValuesChanged += (sender, args) =>
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (_Tray != null) _Tray.Icon = LoadIcon();
                    });
                };
            }
        }

        private void WatchForUpdates()
        {
            // The daily check follows update.autoCheck and MUX_NO_UPDATE; between checks this only reads the shared
            // record, so a check by mux update or the dashboard shows here too. The tray links to the release page
            // and never installs.
            try
            {
                _UpdateWatcher = new UpdateWatcher(UpdateNotifier.ForCurrentProcess(), () => SettingsLoader.LoadSettings().Update, result =>
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowUpdate(result)));
                _UpdateWatcher.Start();
                if (ApplicationLifetime is IControlledApplicationLifetime lifetime) lifetime.Exit += (sender, args) => _UpdateWatcher?.Dispose();
            }
            catch (Exception)
            {
                // The tray works without update notices.
            }
        }

        private void ShowUpdate(UpdateCheckResult result)
        {
            if (_Tray == null || AgentMenu.UpdateLine(result) == AgentMenu.UpdateLine(_Update)) return;
            _Update = result;
            bool running = _Host != null && _Host.IsRunning;
            _Tray.Menu = Render(AgentMenu.Tray(running ? _Host!.BaseUrl : null, _Host?.Cloud?.Status, _Update));
        }

        private NativeMenu Render(IEnumerable<TrayMenuEntry> entries)
        {
            NativeMenu menu = new NativeMenu();
            foreach (TrayMenuEntry entry in entries)
            {
                if (entry.Kind == TrayMenuEntryKindEnum.Separator)
                {
                    menu.Items.Add(new NativeMenuItemSeparator());
                    continue;
                }

                NativeMenuItem item = new NativeMenuItem(entry.Header) { IsEnabled = entry.IsEnabled };
                if (entry.Kind == TrayMenuEntryKindEnum.Submenu)
                {
                    item.Menu = Render(entry.Children);
                }
                else if (entry.Command != TrayCommandEnum.None)
                {
                    TrayCommandEnum command = entry.Command;
                    string argument = entry.Argument;
                    item.Click += (sender, args) => Execute(command, argument);
                    if (command == TrayCommandEnum.MuxCloud) _CloudItem = item;
                }

                menu.Items.Add(item);
            }

            return menu;
        }

        private void Execute(TrayCommandEnum command, string argument)
        {
            switch (command)
            {
                case TrayCommandEnum.OpenDashboard:
                    _Host?.LaunchDashboard();
                    break;
                case TrayCommandEnum.OpenTerminal:
                    _Host?.LaunchTerminal();
                    break;
                case TrayCommandEnum.OpenDesktop:
                    _Host?.LaunchDesktop();
                    break;
                case TrayCommandEnum.MuxCloud:
                    OnCloudClicked();
                    break;
                case TrayCommandEnum.Settings:
                    _Host?.LaunchDashboard("#settings");
                    break;
                case TrayCommandEnum.OpenUrl:
                    AgentHost.OpenUrl(argument);
                    break;
                case TrayCommandEnum.OpenDataFolder:
                    AgentHost.OpenUrl(SettingsLoader.GetConfigDirectory());
                    break;
                case TrayCommandEnum.OpenAgentLog:
                    OpenAgentLog();
                    break;
                case TrayCommandEnum.About:
                    ShowAbout();
                    break;
                case TrayCommandEnum.Quit:
                    Quit();
                    break;
            }
        }

        private void OnCloudClicked()
        {
            CloudStatus? status = _Host?.Cloud?.Status;
            if (status != null && status.State == CloudStateEnum.Connected && !string.IsNullOrEmpty(status.ServerUrl))
            {
                AgentHost.OpenUrl(status.ServerUrl);
                return;
            }

            // Sign in from the dashboard's Settings view, which hosts the Mux Cloud panel.
            _Host?.LaunchDashboard("#settings");
        }

        private static void OpenAgentLog()
        {
            // The log exists once the agent has been started detached; otherwise show the folder it would be in.
            string directory = SettingsLoader.GetConfigDirectory();
            string log = Path.Combine(directory, AgentProcessStarter.LogFileName);
            AgentHost.OpenUrl(File.Exists(log) ? log : directory);
        }

        internal static WindowIcon? LoadIcon()
        {
            // A single green glyph is used for the taskbar/notification icon on both light and dark taskbars,
            // matching the rest of the app. Load the full-resolution PNG (not the tiny .ico) so it renders
            // crisp and full-size rather than small and blurry.
            string resource = "Mux.Agent.logo-green.png";
            try
            {
                Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
                if (stream == null) return null;
                using (stream)
                {
                    return new WindowIcon(stream);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static IPlatformSettings? CurrentPlatformSettings
        {
            get
            {
                try { return Application.Current?.PlatformSettings; }
                catch (Exception) { return null; }
            }
        }

        private void ShowAbout()
        {
            // While a window is open the agent shows in the Dock (with the mux icon) so the window can be found
            // and focused; it returns to menu-bar-only when the window closes.
            if (OperatingSystem.IsMacOS())
            {
                MacActivationPolicy.ShowInDock();
                if (!MacDockIcon.IsRunningFromBundle())
                {
                    using (Stream? icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("Mux.Agent.icon-macos.png"))
                    {
                        MacDockIcon.TryApply(icon);
                    }
                }
            }

            AboutWindow window = new AboutWindow();
            window.Closed += (closedSender, args) =>
            {
                if (OperatingSystem.IsMacOS())
                {
                    MacActivationPolicy.HideFromDock();
                }
            };
            window.Show();
            window.Activate();
        }

        private void Quit()
        {
            _Host?.Stop();
            if (_Tray != null) _Tray.IsVisible = false;

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
            }
        }
    }
}
