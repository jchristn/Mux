namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Net.Http;
    using System.Net.Sockets;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Server;

    /// <summary>
    /// A real <see cref="MuxServer"/> on a free loopback port with an isolated config directory, plus an
    /// <see cref="HttpClient"/> that never stores cookies (tests send them explicitly). Dispose stops the server and
    /// restores <c>MUX_CONFIG_DIR</c>.
    /// </summary>
    public sealed class LocalServerFixture : IDisposable
    {
        #region Public-Members

        /// <summary>The running server.</summary>
        public MuxServer Server { get; }

        /// <summary>The bound port.</summary>
        public int Port { get; }

        /// <summary>The server's API key.</summary>
        public string Key { get; }

        /// <summary>The isolated config directory.</summary>
        public string ConfigDirectory { get; }

        /// <summary><c>http://127.0.0.1:PORT</c>.</summary>
        public string BaseUrl => "http://127.0.0.1:" + Port;

        /// <summary>An HTTP client with cookies and redirects off.</summary>
        public HttpClient Http { get; }

        #endregion

        #region Private-Members

        private readonly string _Root;
        private readonly string? _OriginalConfigDir;

        #endregion

        #region Constructors-and-Factories

        private LocalServerFixture(MuxServer server, int port, string key, string root, string? originalConfigDir)
        {
            Server = server;
            Port = port;
            Key = key;
            _Root = root;
            ConfigDirectory = Path.Combine(root, "config");
            _OriginalConfigDir = originalConfigDir;
            Http = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };
        }

        /// <summary>
        /// Start a server.
        /// </summary>
        /// <param name="key">The API key.</param>
        /// <param name="configure">Optional settings tweak before start.</param>
        /// <param name="endpoints">The endpoints the server serves; null serves none.</param>
        /// <returns>The fixture.</returns>
        public static LocalServerFixture Start(string key, Action<RestServerSettings>? configure = null, List<EndpointConfig>? endpoints = null)
        {
            string root = Path.Combine(Path.GetTempPath(), "mux-lss-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "config"));
            string? original = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", Path.Combine(root, "config"));
            List<EndpointConfig> served = endpoints ?? new List<EndpointConfig>();
            for (int attempt = 0; attempt < 10; attempt++)
            {
                RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = key, Port = FreeLoopbackPort() };
                configure?.Invoke(rest);
                MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(Path.Combine(root, "sessions")), () => served);
                try
                {
                    candidate.Start();
                    return new LocalServerFixture(candidate, rest.Port, key, root, original);
                }
                catch (Exception)
                {
                    candidate.Dispose();
                    Thread.Sleep(50);
                }
            }

            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", original);
            throw new AssertionFailedException("server failed to bind a loopback port");
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Send a request.
        /// </summary>
        /// <param name="method">HTTP method.</param>
        /// <param name="path">Path, for example <c>/v3.0/api/sessions</c>.</param>
        /// <param name="bearer">Bearer token, or null.</param>
        /// <param name="json">JSON body, or null.</param>
        /// <param name="headers">Extra headers, or null.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The response; the caller disposes it.</returns>
        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? bearer, string? json, Dictionary<string, string>? headers, CancellationToken ct)
        {
            using HttpRequestMessage request = new HttpRequestMessage(method, BaseUrl + path);
            if (bearer != null) request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            if (headers != null)
            {
                foreach (KeyValuePair<string, string> header in headers)
                {
                    if (header.Key == "Host") request.Headers.Host = header.Value;
                    else request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            return await Http.SendAsync(request, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Sign in with a bootstrap code or key at <c>POST /v3.0/api/session</c> and return the cookie pair
        /// (<c>name=value</c>), or null when refused.
        /// </summary>
        /// <param name="body">The JSON body.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The cookie pair, or null.</returns>
        public async Task<string?> SignInAsync(string body, CancellationToken ct)
        {
            using HttpResponseMessage response = await SendAsync(HttpMethod.Post, "/v3.0/api/session", null, body, null, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || !response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? values)) return null;
            foreach (string value in values) return value.Split(';')[0];
            return null;
        }

        /// <summary>A free loopback TCP port.</summary>
        /// <returns>The port.</returns>
        public static int FreeLoopbackPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        /// <summary>Stop the server and restore the environment.</summary>
        public void Dispose()
        {
            try { Server.Stop(); } catch (Exception) { }
            try { Server.Dispose(); } catch (Exception) { }
            Http.Dispose();
            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", _OriginalConfigDir);
            try { Directory.Delete(_Root, true); } catch (Exception) { }
        }

        #endregion
    }
}
