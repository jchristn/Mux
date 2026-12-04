namespace Mux.Core.Settings
{
    using System;
    using Mux.Core.Endpoints;

    /// <summary>
    /// One subscription to every configuration change in a configuration directory, for an in-process surface (the
    /// desktop app now, the terminal app's endpoint controller later): an <see cref="EndpointsFileWatcher"/> and a
    /// <see cref="ConfigFileWatcher"/> started together. Each event is handed to the dispatch callback given at
    /// construction, so a UI surface can marshal it onto its own thread in one place; without one, handlers run on the
    /// watcher's timer thread.
    /// <para>Thread safety: safe for concurrent use. Handlers must not throw.</para>
    /// </summary>
    public sealed class ConfigChangeSubscription : IDisposable
    {
        #region Public-Members

        /// <summary>The configuration directory watched.</summary>
        public string ConfigDirectory { get; }

        #endregion

        #region Private-Members

        private readonly Action<Action> _Dispatch;
        private readonly EndpointsFileWatcher _Endpoints;
        private readonly ConfigFileWatcher _Config;
        private bool _Disposed;

        #endregion

        #region Public-Events

        /// <summary>Raised, through the dispatch callback, when the endpoint list on disk changed.</summary>
        public event EventHandler<EndpointsChangedEventArgs>? EndpointsChanged;

        /// <summary>Raised, through the dispatch callback, once per other configuration file that changed.</summary>
        public event EventHandler<ConfigChangedEventArgs>? ConfigChanged;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate and start watching.
        /// </summary>
        /// <param name="configDirectory">The configuration directory; null for the active one (<see cref="Settings.ConfigDirectory.Resolve"/>).</param>
        /// <param name="dispatch">Runs each event handler call, for example by posting it to a UI thread; null runs it
        /// directly on the watcher's thread.</param>
        public ConfigChangeSubscription(string? configDirectory = null, Action<Action>? dispatch = null)
        {
            ConfigDirectory = string.IsNullOrWhiteSpace(configDirectory) ? Settings.ConfigDirectory.Resolve() : configDirectory!;
            _Dispatch = dispatch ?? (action => action());
            _Endpoints = new EndpointsFileWatcher(ConfigDirectory);
            _Config = new ConfigFileWatcher(ConfigDirectory);
            _Endpoints.Changed += (sender, args) => _Dispatch(() => EndpointsChanged?.Invoke(this, args));
            _Config.Changed += (sender, args) => _Dispatch(() => ConfigChanged?.Invoke(this, args));
            _Endpoints.Start();
            _Config.Start();
        }

        #endregion

        #region Public-Methods

        /// <summary>Stop watching. Safe to call more than once.</summary>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            _Endpoints.Dispose();
            _Config.Dispose();
        }

        #endregion
    }
}
