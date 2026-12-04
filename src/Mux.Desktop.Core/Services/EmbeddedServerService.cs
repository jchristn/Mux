namespace Mux.Desktop.Services
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Server;

    /// <summary>
    /// Runs the optional embedded REST + dashboard server (<c>mux serve</c>) in-process for the desktop app
    /// (§12 / row 42). It reuses the same wiring as <c>ServeCommand</c>/<c>AgentHost</c>: it binds
    /// <see cref="Mux.Server.MuxServer"/> to the configured loopback host/port, generates and persists a local
    /// API key when none is stored, opens the shared usage store so the dashboard has data, and records the
    /// server's own chat calls. It is off by default and never required — the desktop always drives the engine
    /// in-process. A process-wide singleton (<see cref="Instance"/>) keeps the server alive across window opens
    /// so toggling it from any view is consistent.
    /// </summary>
    public sealed class EmbeddedServerService
    {
        #region Private-Members

        private static readonly EmbeddedServerService _Instance = new EmbeddedServerService();
        private readonly object _Sync = new object();

        private readonly RunRegistry _Runs = new RunRegistry();
        private MuxServer? _Server;
        private Mux.Server.Cloud.CloudTunnelHost? _Cloud;
        private UsageTelemetry? _Telemetry;
        private string? _BaseUrl;
        private string? _ApiKey;
        private bool _AuthEnabled;
        private string? _LastError;

        #endregion

        #region Constructors-and-Factories

        private EmbeddedServerService()
        {
        }

        #endregion

        #region Public-Members

        /// <summary>The process-wide embedded-server controller.</summary>
        public static EmbeddedServerService Instance
        {
            get => _Instance;
        }

        /// <summary>
        /// The process-wide run registry the desktop records its in-process runs into. When the embedded
        /// server is running it exposes this same registry over the WebSocket bridge, so a desktop run can be
        /// mirrored live by another surface (the dashboard or the VS Code extension). Always non-null, so the
        /// turn runner can record unconditionally whether or not the server is up.
        /// </summary>
        public RunRegistry SharedRuns
        {
            get => _Runs;
        }

        /// <summary>Whether the embedded server is currently listening.</summary>
        public bool IsRunning
        {
            get
            {
                lock (_Sync)
                {
                    return _Server != null;
                }
            }
        }

        /// <summary>The base URL the server is bound to, or null when stopped.</summary>
        public string? BaseUrl
        {
            get
            {
                lock (_Sync)
                {
                    return _BaseUrl;
                }
            }
        }

        /// <summary>The dashboard URL, or null when stopped.</summary>
        public string? DashboardUrl
        {
            get
            {
                lock (_Sync)
                {
                    return _BaseUrl == null ? null : _BaseUrl + "/dashboard";
                }
            }
        }

        /// <summary>
        /// A dashboard URL that opens signed in (a single-use bootstrap code, valid 60 seconds, in the fragment), or null
        /// when stopped. Create one per launch.
        /// </summary>
        /// <param name="view">Optional view fragment such as <c>#settings</c>; null for home.</param>
        /// <returns>The URL or null.</returns>
        public string? CreateDashboardLaunchUrl(string? view)
        {
            lock (_Sync)
            {
                return _Server == null ? null : DashboardLaunch.CreateUrl(_Server, view);
            }
        }

        /// <summary>The health-check URL, or null when stopped.</summary>
        public string? HealthUrl
        {
            get
            {
                lock (_Sync)
                {
                    return _BaseUrl == null ? null : _BaseUrl + "/v3.0/api/health";
                }
            }
        }

        /// <summary>The effective local API key while running, or null when auth is disabled or stopped.</summary>
        public string? ApiKey
        {
            get
            {
                lock (_Sync)
                {
                    return _ApiKey;
                }
            }
        }

        /// <summary>Whether API-key auth is enforced for the running server.</summary>
        public bool AuthEnabled
        {
            get
            {
                lock (_Sync)
                {
                    return _AuthEnabled;
                }
            }
        }

        /// <summary>The reason the most recent <see cref="Start"/> failed, or null when it succeeded.</summary>
        public string? LastError
        {
            get
            {
                lock (_Sync)
                {
                    return _LastError;
                }
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Start the embedded server, binding the configured loopback host/port. A no-op when already running.
        /// Resolves settings fresh on each start so edits to the REST config take effect. On failure (for
        /// example a port already in use) the server is left stopped and <see cref="LastError"/> is set.
        /// </summary>
        /// <returns>True when the server is listening after the call; false when the start failed.</returns>
        public bool Start()
        {
            lock (_Sync)
            {
                if (_Server != null)
                {
                    return true;
                }

                _LastError = null;

                MuxServer? server = null;
                UsageTelemetry? telemetry = null;
                try
                {
                    MuxSettings settings = SettingsLoader.LoadSettings();
                    RestServerSettings rest = settings.Rest;

                    // Resolve the effective API key exactly as ServeCommand does: a stored key is expanded; a
                    // blank key is generated and persisted so the next run reuses it. Auth is always on here.
                    string apiKey;
                    string? stored = rest.ApiKey;
                    if (!string.IsNullOrWhiteSpace(stored))
                    {
                        apiKey = SettingsLoader.ExpandEnvironmentVariables(stored);
                    }
                    else
                    {
                        apiKey = Mux.Core.Security.ApiKeyGenerator.GenerateKey();
                        rest.ApiKey = apiKey;
                        try { SettingsLoader.SaveSettings(settings); } catch (Exception) { }
                    }

                    rest.ApiKey = apiKey;

                    // Pre-check the port so a clash (another mux server, the tray agent, or an unrelated
                    // process already bound) surfaces a clear message instead of a raw socket exception.
                    if (!IsPortAvailable(rest.Hostname, rest.Port))
                    {
                        _LastError = "Port " + rest.Port + " on " + rest.Hostname + " is already in use — another mux server (or the tray agent) may already be running. Change the REST port in Settings or stop the other server.";
                        return false;
                    }

                    string sessionsDir = Path.Combine(SettingsLoader.GetConfigDirectory(), "sessions");
                    SessionStore sessionStore = new SessionStore(sessionsDir);

                    telemetry = UsageTelemetry.Create(settings, SettingsLoader.GetConfigDirectory(), null);
                    UsageQueryService? usageQuery = telemetry.CreateQueryService(
                        () => SettingsLoader.LoadPricing(),
                        new Mux.Core.Telemetry.SessionStoreMetadataIndex(sessionStore));

                    server = new MuxServer(
                        rest,
                        Defaults.ProductVersion,
                        sessionStore,
                        () => SettingsLoader.LoadEndpoints(),
                        logger: null,
                        usageQuery: usageQuery,
                        usageRecorder: telemetry.Recorder,
                        allowInteractiveTools: false,
                        runs: _Runs);

                    server.Start();

                    // POST /v3.0/api/restart: stop and start again with the saved settings (raised off the request thread).
                    server.Admin.RestartRequested += (sender, e) =>
                    {
                        Stop();
                        Start();
                    };

                    // When the desktop app's embedded server owns the hub port, it also runs the Mux Cloud tunnel
                    // (the config-directory lock keeps it to one tunnel per machine).
                    try
                    {
                        _Cloud = new Mux.Server.Cloud.CloudTunnelHost(server, Defaults.ProductVersion);
                        _Cloud.Start();
                    }
                    catch (Exception)
                    {
                        _Cloud = null;
                    }

                    _Server = server;
                    _Telemetry = telemetry;
                    _BaseUrl = server.BaseUrl;
                    _ApiKey = apiKey;
                    _AuthEnabled = true;
                    return true;
                }
                catch (Exception ex)
                {
                    _LastError = ex.Message;
                    try { server?.Dispose(); } catch (Exception) { }
                    try { telemetry?.Dispose(); } catch (Exception) { }
                    return false;
                }
            }
        }

        /// <summary>
        /// Stop the embedded server and release its resources. A no-op when not running.
        /// </summary>
        public void Stop()
        {
            lock (_Sync)
            {
                try { _Cloud?.Dispose(); } catch (Exception) { }
                _Cloud = null;
                try { _Server?.Dispose(); } catch (Exception) { }
                try { _Telemetry?.Dispose(); } catch (Exception) { }
                _Server = null;
                _Telemetry = null;
                _BaseUrl = null;
                _ApiKey = null;
                _AuthEnabled = false;
            }
        }

        /// <summary>
        /// Toggle the server: start it when stopped, stop it when running.
        /// </summary>
        /// <returns>True when the server is running after the call.</returns>
        public bool Toggle()
        {
            if (IsRunning)
            {
                Stop();
                return false;
            }

            return Start();
        }

        #endregion

        #region Private-Methods

        private static bool IsPortAvailable(string? hostname, int port)
        {
            // Try to bind a listener on the same host/port the server will use. If the bind succeeds the port
            // is free (we release it immediately); a SocketException means it is already taken. Unknown hosts
            // fall back to loopback. Best-effort — any other failure is treated as "available" so the real
            // bind attempt can still surface the authoritative error.
            System.Net.IPAddress address;
            if (string.IsNullOrWhiteSpace(hostname)
                || string.Equals(hostname, "localhost", StringComparison.OrdinalIgnoreCase)
                || !System.Net.IPAddress.TryParse(hostname, out address!))
            {
                address = System.Net.IPAddress.Loopback;
            }

            System.Net.Sockets.TcpListener? listener = null;
            try
            {
                listener = new System.Net.Sockets.TcpListener(address, port);
                listener.Start();
                return true;
            }
            catch (System.Net.Sockets.SocketException)
            {
                return false;
            }
            catch (Exception)
            {
                return true;
            }
            finally
            {
                try { listener?.Stop(); } catch (Exception) { }
            }
        }

        #endregion
    }
}
