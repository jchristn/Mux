namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using Mux.Core.Endpoints;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Keeps the interactive shell in step with configuration changes made anywhere (another surface, another
    /// process, a hand edit), through one <see cref="ConfigChangeSubscription"/> whose events are posted to the shell's
    /// UI thread: <c>endpoints_changed</c> reloads the active endpoint, and <c>config_changed</c> reloads the active
    /// prompt profile (<c>prompts</c>), reconnects MCP servers (<c>mcpServers</c>), and rescans skills
    /// (<c>skills</c>). Lists the shell shows (the endpoint picker, the MCP manager) are read when they open, so they
    /// need no reload.
    /// </summary>
    internal sealed class TuiConfigWatch : IDisposable
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private readonly object _Gate = new object();
        private ConfigChangeSubscription? _Subscription;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiConfigWatch"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiConfigWatch(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>Whether the subscription is running.</summary>
        internal bool IsWatching
        {
            get
            {
                lock (_Gate) return _Subscription != null;
            }
        }

        /// <summary>
        /// Starts watching the active configuration directory. Takes the stored active endpoint and prompt profile as
        /// the versions the session runs on first, so only later changes are applied. Calling it again, or after the
        /// shell was disposed, has no effect. Best-effort: a watcher that cannot start leaves the shell as it was.
        /// </summary>
        internal void Start()
        {
            lock (_Gate)
            {
                if (_Subscription != null || _Context.Disposed) return;
            }

            _Controllers.Endpoints.BeginWatching();
            _Controllers.ModelSettings.BeginWatching();
            if (_Context.McpServersSnapshot == null) _Context.McpServersSnapshot = McpServersSnapshot();

            ConfigChangeSubscription subscription;
            try
            {
                subscription = new ConfigChangeSubscription(SettingsLoader.GetConfigDirectory(), action => _Shell.App.Post(action));
            }
            catch (Exception)
            {
                return;
            }

            subscription.EndpointsChanged += OnEndpointsChanged;
            subscription.ConfigChanged += OnConfigChanged;
            lock (_Gate)
            {
                if (_Subscription == null && !_Context.Disposed)
                {
                    _Subscription = subscription;
                    return;
                }
            }

            subscription.Dispose();
        }

        /// <summary>
        /// The MCP server configuration as stored now, for telling a change made elsewhere from the shell's own.
        /// </summary>
        /// <returns>The serialized server list, or null when it cannot be read.</returns>
        internal static string? McpServersSnapshot()
        {
            try
            {
                List<McpServerConfig> servers = SettingsLoader.LoadMcpServers();
                return JsonSerializer.Serialize(servers);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Applies one configuration change, as the subscription does on the UI thread. Exposed for tests.
        /// </summary>
        /// <param name="section">The section of the file that changed, for example <c>prompts</c>.</param>
        internal void ApplyConfigChange(string section)
        {
            if (string.Equals(section, "prompts", StringComparison.OrdinalIgnoreCase))
            {
                _Controllers.ModelSettings.ReloadPromptProfile();
            }
            else if (string.Equals(section, "mcpServers", StringComparison.OrdinalIgnoreCase))
            {
                string? snapshot = McpServersSnapshot();
                if (snapshot == null || string.Equals(snapshot, _Context.McpServersSnapshot, StringComparison.Ordinal)) return;
                _Context.McpServersSnapshot = snapshot;
                _Context.McpRuntime?.RequestRefresh();
            }
            else if (string.Equals(section, "skills", StringComparison.OrdinalIgnoreCase))
            {
                _Context.SkillRuntime?.RequestRefresh();
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>Stops watching. Safe to call more than once.</summary>
        public void Dispose()
        {
            ConfigChangeSubscription? subscription;
            lock (_Gate)
            {
                subscription = _Subscription;
                _Subscription = null;
            }

            try
            {
                subscription?.Dispose();
            }
            catch (Exception)
            {
            }
        }

        #endregion

        #region Private-Methods

        // Handlers run on the UI thread and must not throw.
        private void OnEndpointsChanged(object? sender, EndpointsChangedEventArgs args)
        {
            if (_Context.Disposed) return;
            try
            {
                _Controllers.Endpoints.ReloadActiveEndpoint();
            }
            catch (Exception)
            {
            }
        }

        private void OnConfigChanged(object? sender, ConfigChangedEventArgs args)
        {
            if (_Context.Disposed) return;
            try
            {
                ApplyConfigChange(args.Section);
            }
            catch (Exception)
            {
            }
        }

        #endregion
    }
}
