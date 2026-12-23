namespace Test.Shared.Support
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Sockets;
    using System.Threading;
    using System.Threading.Tasks;
    using WatsonWebserver;
    using WatsonWebserver.Core;

    /// <summary>
    /// An in-process stand-in for the Weathertop pricing service on a free 127.0.0.1 port. By default it answers from
    /// responses recorded from weathertop.info (<c>src/Test.Shared/Fixtures/Weathertop</c>): <c>GET /v1/providers</c>,
    /// <c>GET /v1/rates?provider=X</c> for anthropic, openai, xai, and google-vertex, and a 404 <c>unknown_provider</c>
    /// problem for any other provider. Tests replace a route for good (<see cref="Set"/>) or for the next calls only
    /// (<see cref="Enqueue"/>), and read every request it received.
    /// </summary>
    public sealed class FakeWeathertopServer : IDisposable
    {
        #region Private-Members

        private readonly Webserver _App;
        private readonly CancellationTokenSource _Stop = new CancellationTokenSource();
        private readonly ConcurrentDictionary<string, FakeWeathertopReply> _Fixed = new ConcurrentDictionary<string, FakeWeathertopReply>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, ConcurrentQueue<FakeWeathertopReply>> _Queued = new ConcurrentDictionary<string, ConcurrentQueue<FakeWeathertopReply>>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentQueue<FakeWeathertopRequest> _Requests = new ConcurrentQueue<FakeWeathertopRequest>();

        #endregion

        #region Public-Members

        /// <summary>The folder of the recorded responses, relative to the repository root.</summary>
        public const string FixtureFolder = "src/Test.Shared/Fixtures/Weathertop";

        /// <summary>Loopback port.</summary>
        public int Port { get; }

        /// <summary>Base URL to put in <c>pricing.weathertop.baseUrl</c>.</summary>
        public string Url => "http://127.0.0.1:" + Port;

        /// <summary>Every request received, in order.</summary>
        public IReadOnlyList<FakeWeathertopRequest> Requests => _Requests.ToArray();

        #endregion

        #region Constructors-and-Factories

        /// <summary>Start on a free loopback port with the recorded responses.</summary>
        /// <exception cref="InvalidOperationException">No loopback port could be bound.</exception>
        public FakeWeathertopServer()
        {
            Set("GET /v1/providers", FakeWeathertopReply.Json(Fixture("providers.json")));
            foreach (string provider in new[] { "anthropic", "openai", "xai", "google-vertex" })
            {
                Set(RatesKey(provider), FakeWeathertopReply.Json(Fixture("rates-" + provider + ".json")));
            }

            Webserver? app = null;
            int port = 0;
            for (int attempt = 0; attempt < 10 && app == null; attempt++)
            {
                port = FreePort();
                Webserver candidate = new Webserver(new WebserverSettings { Hostname = "127.0.0.1", Port = port }, HandleAsync);
                try
                {
                    candidate.Start(_Stop.Token);
                    app = candidate;
                }
                catch (Exception)
                {
                    try { candidate.Dispose(); } catch (Exception) { }
                    Thread.Sleep(50);
                }
            }

            _App = app ?? throw new InvalidOperationException("The fake Weathertop server could not bind a loopback port.");
            Port = port;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The route key of a provider's rates.
        /// </summary>
        /// <param name="provider">The upstream provider id.</param>
        /// <returns>For example <c>GET /v1/rates?provider=openai</c>.</returns>
        public static string RatesKey(string provider)
        {
            return "GET /v1/rates?provider=" + provider;
        }

        /// <summary>
        /// Read a recorded response.
        /// </summary>
        /// <param name="name">The file name, for example <c>rates-openai.json</c>.</param>
        /// <returns>The file text.</returns>
        public static string Fixture(string name)
        {
            return RepositoryRoot.ReadText(FixtureFolder + "/" + name);
        }

        /// <summary>
        /// Answer a route this way from now on.
        /// </summary>
        /// <param name="key">The route key (see <see cref="FakeWeathertopRequest.Key"/>).</param>
        /// <param name="reply">The reply.</param>
        public void Set(string key, FakeWeathertopReply reply)
        {
            _Fixed[key] = reply ?? throw new ArgumentNullException(nameof(reply));
        }

        /// <summary>
        /// Answer the next call of a route this way, before falling back to the fixed reply.
        /// </summary>
        /// <param name="key">The route key.</param>
        /// <param name="replies">The replies, in order.</param>
        public void Enqueue(string key, params FakeWeathertopReply[] replies)
        {
            ConcurrentQueue<FakeWeathertopReply> queue = _Queued.GetOrAdd(key, (string _) => new ConcurrentQueue<FakeWeathertopReply>());
            foreach (FakeWeathertopReply reply in replies)
            {
                queue.Enqueue(reply);
            }
        }

        /// <summary>
        /// How many requests matched a route key.
        /// </summary>
        /// <param name="key">The route key.</param>
        /// <returns>The count.</returns>
        public int Count(string key)
        {
            return _Requests.Count(r => String.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Stop the server.</summary>
        public void Dispose()
        {
            try { _Stop.Cancel(); } catch (Exception) { }
            try { _App.Stop(); } catch (Exception) { }
            try { _App.Dispose(); } catch (Exception) { }
            _Stop.Dispose();
        }

        #endregion

        #region Private-Methods

        private async Task HandleAsync(HttpContextBase ctx)
        {
            string path = ctx.Request.Url.RawWithoutQuery ?? string.Empty;
            string? provider = ctx.Request.Query.Elements["provider"];
            string key = ctx.Request.Method.ToString().ToUpperInvariant() + " " + path + (provider != null ? "?provider=" + provider : string.Empty);
            string raw = ctx.Request.Url.Full ?? string.Empty;
            int question = raw.IndexOf('?');
            _Requests.Enqueue(new FakeWeathertopRequest
            {
                Method = ctx.Request.Method.ToString().ToUpperInvariant(),
                Key = key,
                Query = question >= 0 ? raw.Substring(question + 1) : string.Empty,
                Body = ctx.Request.DataAsString ?? string.Empty,
                UserAgent = ctx.Request.Headers["User-Agent"],
                Accept = ctx.Request.Headers["Accept"]
            });

            FakeWeathertopReply? reply = null;
            if (_Queued.TryGetValue(key, out ConcurrentQueue<FakeWeathertopReply>? queue)) queue.TryDequeue(out reply);
            if (reply == null) _Fixed.TryGetValue(key, out reply);
            if (reply == null)
            {
                reply = path == "/v1/rates"
                    ? FakeWeathertopReply.Problem(404, "unknown_provider", "'" + provider + "'; known: openai, anthropic")
                    : FakeWeathertopReply.Problem(404, "not_found", "No route " + path + ".");
            }

            if (reply.Delay > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(reply.Delay, _Stop.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }

            ctx.Response.StatusCode = reply.Status;
            ctx.Response.ContentType = reply.ContentType;
            foreach (KeyValuePair<string, string> header in reply.Headers)
            {
                ctx.Response.Headers.Add(header.Key, header.Value);
            }

            try
            {
                await ctx.Response.Send(reply.Body).ConfigureAwait(false);
            }
            catch (IOException)
            {
                // The client gave up (a timeout test); nothing to answer.
            }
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
