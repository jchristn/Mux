namespace Test.Shared.Support
{
    using System;
    using System.IO;
    using System.Net;
    using System.Net.Http;
    using System.Net.Sockets;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Server;

    /// <summary>
    /// A real <see cref="MuxServer"/> on a loopback port whose endpoints come from an isolated temporary config
    /// directory, for cases that drive the endpoint REST routes the way the dashboard, VS Code, and the mobile app do.
    /// The process-wide <c>MUX_CONFIG_DIR</c> points at the directory while the hub lives (the server's request threads
    /// do not inherit an <c>AsyncLocal</c> override), and is restored on disposal.
    /// <para>Thread safety: not thread safe; one case owns one hub.</para>
    /// </summary>
    public sealed class EndpointTestHub : IDisposable
    {
        #region Private-Members

        private const string _ApiKey = "endpoint-hub-key";
        private readonly string? _PreviousConfigDirectory;
        private readonly IDisposable _Override;
        private readonly MuxServer _Server;
        private readonly HttpClient _Http;
        private readonly UsageTelemetry? _Usage;
        private bool _Disposed;

        #endregion

        #region Public-Members

        /// <summary>The isolated config directory holding <c>endpoints.json</c>.</summary>
        public string ConfigDirectory { get; }

        /// <summary>The API root, for example <c>http://127.0.0.1:5123/v3.0/api</c>.</summary>
        public string ApiRoot { get; }

        /// <summary>The server root without a path, for example <c>http://127.0.0.1:5123</c>.</summary>
        public string BaseUrl
        {
            get { return ApiRoot.Substring(0, ApiRoot.Length - "/v3.0/api".Length); }
        }

        /// <summary>The API key the hub's server accepts.</summary>
        public string ApiKey
        {
            get { return _ApiKey; }
        }

        /// <summary>The running server, for its route table.</summary>
        public MuxServer Server
        {
            get { return _Server; }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Create the config directory and start the hub without usage telemetry (the usage routes answer empty).
        /// </summary>
        /// <exception cref="InvalidOperationException">No loopback port could be bound.</exception>
        public EndpointTestHub() : this(false)
        {
        }

        /// <summary>
        /// Create the config directory and start the hub.
        /// </summary>
        /// <param name="usageTelemetry">True to open a usage store in the config directory and wire its query service and
        /// recorder the way <c>mux serve</c> does, so the usage routes read and the server's chat calls are recorded.</param>
        /// <exception cref="InvalidOperationException">No loopback port could be bound.</exception>
        public EndpointTestHub(bool usageTelemetry)
        {
            ConfigDirectory = Path.Combine(Path.GetTempPath(), "mux_ephub_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(ConfigDirectory);
            _PreviousConfigDirectory = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", ConfigDirectory);
            _Override = SettingsLoader.PushConfigDirectoryOverride(ConfigDirectory);

            UsageQueryService? usageQuery = null;
            if (usageTelemetry)
            {
                _Usage = UsageTelemetry.Create(SettingsLoader.LoadSettings(), ConfigDirectory, null);
                usageQuery = _Usage.CreateQueryService(() => SettingsLoader.LoadPricing());
            }

            MuxServer? server = null;
            int port = 0;
            for (int attempt = 0; attempt < 10 && server == null; attempt++)
            {
                port = FreePort();
                RestServerSettings settings = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = _ApiKey, Port = port };
                MuxServer candidate = new MuxServer(settings, "9.9.9-test", new SessionStore(Path.Combine(ConfigDirectory, "sessions")), () => SettingsLoader.LoadEndpoints(), null, usageQuery, _Usage?.Recorder);
                try
                {
                    candidate.Start();
                    server = candidate;
                }
                catch (Exception)
                {
                    candidate.Dispose();
                    Thread.Sleep(50);
                }
            }

            if (server == null)
            {
                _Usage?.Dispose();
                Restore();
                throw new InvalidOperationException("The endpoint test hub could not bind a loopback port.");
            }

            _Server = server;
            ApiRoot = "http://127.0.0.1:" + port + "/v3.0/api";
            _Http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            _Http.DefaultRequestHeaders.Add("Authorization", "Bearer " + _ApiKey);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Send a request and return the response body, failing the case on a non-success status.
        /// </summary>
        /// <param name="method">HTTP method.</param>
        /// <param name="path">Path below <see cref="ApiRoot"/>, for example <c>/endpoints</c>.</param>
        /// <param name="json">JSON body, or null for none.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The response body.</returns>
        /// <exception cref="AssertionFailedException">The status is not 2xx.</exception>
        public async Task<string> SendAsync(HttpMethod method, string path, string? json, CancellationToken token)
        {
            await WaitReadyAsync(token).ConfigureAwait(false);
            using HttpRequestMessage request = new HttpRequestMessage(method, ApiRoot + path);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await _Http.SendAsync(request, token).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new AssertionFailedException(method + " " + path + " returned " + (int)response.StatusCode + ": " + body);
            }

            return body;
        }

        /// <summary>
        /// Send a prepared request (with the hub's key) and return the response whatever its status.
        /// </summary>
        /// <param name="request">The request; its URI must be absolute, for example <see cref="ApiRoot"/> plus a path.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The response; the caller disposes it.</returns>
        public async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, CancellationToken token)
        {
            await WaitReadyAsync(token).ConfigureAwait(false);
            return await _Http.SendAsync(request, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Stop the hub, restore <c>MUX_CONFIG_DIR</c>, and delete the config directory.
        /// </summary>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            _Http.Dispose();
            _Server.Dispose();
            _Usage?.Dispose();
            Restore();
            try
            {
                if (Directory.Exists(ConfigDirectory)) Directory.Delete(ConfigDirectory, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        #endregion

        #region Private-Methods

        private async Task WaitReadyAsync(CancellationToken token)
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                try
                {
                    using HttpResponseMessage health = await _Http.GetAsync(ApiRoot + "/health", token).ConfigureAwait(false);
                    return;
                }
                catch (HttpRequestException)
                {
                    await Task.Delay(50, token).ConfigureAwait(false);
                }
            }
        }

        private void Restore()
        {
            _Override.Dispose();
            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", _PreviousConfigDirectory);
        }

        private static int FreePort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        #endregion
    }
}
