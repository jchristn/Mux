namespace Mux.Desktop.Shell
{
    using System;
    using Avalonia.Controls;
    using Avalonia.Threading;
    using Mux.Core.Endpoints;
    using Mux.Core.Settings;
    using Mux.Desktop.Views;

    /// <summary>
    /// Keeps the desktop in step with configuration changes made anywhere (another surface, another process, a hand
    /// edit): watches the active configuration directory through a <see cref="ConfigChangeSubscription"/>, reloads the
    /// header model picker when the endpoint list changes, and reloads an open Endpoints window or other configuration
    /// window when its file changes. Events arrive on the
    /// UI thread.
    /// </summary>
    internal sealed class ConfigWatchController : IDisposable
    {
        private readonly MainWindow _Shell;
        private ConfigChangeSubscription? _Subscription;

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal ConfigWatchController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        // Raised on the UI thread when the endpoint list on disk changed.
        internal event EventHandler<EndpointsChangedEventArgs>? EndpointsChanged;

        // Raised on the UI thread once per other configuration file that changed.
        internal event EventHandler<ConfigChangedEventArgs>? ConfigChanged;

        internal void Start()
        {
            if (_Subscription != null) return;
            try
            {
                ConfigChangeSubscription subscription = new ConfigChangeSubscription(_Shell.ConfigDirectory, action => Dispatcher.UIThread.Post(action));
                subscription.EndpointsChanged += OnEndpointsChanged;
                subscription.ConfigChanged += (sender, args) => ConfigChanged?.Invoke(this, args);
                _Subscription = subscription;
            }
            catch (Exception)
            {
                // Best-effort: without a watcher the picker still reloads after the desktop's own changes.
            }
        }

        // Reloads an open Endpoints window whenever the list changes, until it closes. While a dialog of the window is
        // open (an endpoint being edited), the reload waits until the window is active again.
        internal void Track(EndpointsWindow window)
        {
            if (window == null) return;
            bool pending = false;
            EventHandler<EndpointsChangedEventArgs> handler = (sender, args) =>
            {
                if (window.OwnedWindows.Count > 0) { pending = true; return; }
                window.ReloadFromDisk();
            };
            EventHandler activated = (sender, args) =>
            {
                if (!pending || window.OwnedWindows.Count > 0) return;
                pending = false;
                Dispatcher.UIThread.Post(window.ReloadFromDisk, DispatcherPriority.Background);
            };
            EndpointsChanged += handler;
            window.Activated += activated;
            window.Closed += (sender, args) =>
            {
                EndpointsChanged -= handler;
                window.Activated -= activated;
            };
        }

        // Reloads an open configuration window whenever its file changes (config_changed for its section), until it
        // closes. While a dialog of the window is open (a record being edited), the reload waits until the window is
        // active again, so the edit in progress is never replaced under the user.
        internal void Track(Window window, string section, Action reload)
        {
            if (window == null || reload == null) return;
            bool pending = false;
            EventHandler<ConfigChangedEventArgs> handler = (sender, args) =>
            {
                if (!string.Equals(args.Section, section, StringComparison.OrdinalIgnoreCase)) return;
                if (window.OwnedWindows.Count > 0) { pending = true; return; }
                reload();
            };
            EventHandler activated = (sender, args) =>
            {
                if (!pending || window.OwnedWindows.Count > 0) return;
                pending = false;
                Dispatcher.UIThread.Post(reload, DispatcherPriority.Background);
            };
            ConfigChanged += handler;
            window.Activated += activated;
            window.Closed += (sender, args) =>
            {
                ConfigChanged -= handler;
                window.Activated -= activated;
            };
        }

        /// <summary>Stop watching. Safe to call more than once.</summary>
        public void Dispose()
        {
            try { _Subscription?.Dispose(); } catch (Exception) { }
            _Subscription = null;
        }

        private void OnEndpointsChanged(object? sender, EndpointsChangedEventArgs args)
        {
            _Shell.ModelController.PopulateModelPicker();
            EndpointsChanged?.Invoke(this, args);
        }
    }
}
