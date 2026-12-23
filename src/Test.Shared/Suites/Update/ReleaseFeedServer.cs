namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Net.Sockets;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A release feed on <c>127.0.0.1</c> laid out like GitHub releases: <c>/releases/latest</c> redirects to
    /// <c>/releases/tag/v{latest}</c>, and files are served at <c>/releases/download/v{version}/{name}</c>.
    /// </summary>
    public sealed class ReleaseFeedServer : IDisposable
    {
        #region Public-Members

        /// <summary>The release base URL, for example <c>http://127.0.0.1:5123/releases</c>.</summary>
        public string BaseUrl
        {
            get => "http://127.0.0.1:" + _Port + "/releases";
        }

        /// <summary>The version <c>/latest</c> redirects to, or null to answer 404.</summary>
        public string? Latest { get; set; } = null;

        /// <summary>The paths requested so far, in order.</summary>
        public List<string> Requests
        {
            get
            {
                lock (_Lock) return new List<string>(_Requests);
            }
        }

        #endregion

        #region Private-Members

        private readonly Dictionary<string, byte[]> _Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly List<string> _Requests = new List<string>();
        private readonly object _Lock = new object();
        private readonly CancellationTokenSource _Stop = new CancellationTokenSource();
        private HttpListener _Listener = new HttpListener();
        private int _Port;
        private Task? _Loop;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Start the feed on a free port.
        /// </summary>
        public ReleaseFeedServer()
        {
            for (int attempt = 1; ; attempt++)
            {
                _Port = FreePort();
                _Listener = new HttpListener();
                _Listener.Prefixes.Add("http://127.0.0.1:" + _Port + "/");
                try
                {
                    _Listener.Start();
                    break;
                }
                catch (HttpListenerException) when (attempt < 10)
                {
                    _Listener.Close();
                }
            }

            _Loop = Task.Run(() => LoopAsync(_Stop.Token));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Serve a file of a release.
        /// </summary>
        /// <param name="version">The version.</param>
        /// <param name="name">The file name.</param>
        /// <param name="content">The bytes.</param>
        public void Put(string version, string name, byte[] content)
        {
            lock (_Lock) _Files["/releases/download/v" + version + "/" + name] = content;
        }

        /// <summary>
        /// Stop serving a file of a release.
        /// </summary>
        /// <param name="version">The version.</param>
        /// <param name="name">The file name.</param>
        public void Remove(string version, string name)
        {
            lock (_Lock) _Files.Remove("/releases/download/v" + version + "/" + name);
        }

        /// <summary>
        /// How many requests asked for paths containing the text.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>The count.</returns>
        public int CountRequests(string text)
        {
            int count = 0;
            foreach (string path in Requests) if (path.Contains(text, StringComparison.Ordinal)) count++;
            return count;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _Stop.Cancel();
            try { _Listener.Stop(); } catch (ObjectDisposedException) { }
            try { _Loop?.Wait(TimeSpan.FromSeconds(5)); } catch (AggregateException) { }
            _Listener.Close();
            _Stop.Dispose();
        }

        #endregion

        #region Private-Methods

        private async Task LoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _Listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (HttpListenerException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                Handle(context);
            }
        }

        private void Handle(HttpListenerContext context)
        {
            string path = Uri.UnescapeDataString(context.Request.Url?.AbsolutePath ?? string.Empty);
            byte[]? body = null;
            lock (_Lock)
            {
                _Requests.Add(path);
                if (_Files.TryGetValue(path, out byte[]? found)) body = found;
            }

            try
            {
                if (path == "/releases/latest")
                {
                    if (Latest == null)
                    {
                        context.Response.StatusCode = 404;
                    }
                    else
                    {
                        context.Response.StatusCode = 302;
                        context.Response.RedirectLocation = "/releases/tag/v" + Latest;
                    }
                }
                else if (path.StartsWith("/releases/tag/", StringComparison.Ordinal))
                {
                    body = System.Text.Encoding.UTF8.GetBytes("<html>release</html>");
                    context.Response.StatusCode = 200;
                }
                else
                {
                    context.Response.StatusCode = body == null ? 404 : 200;
                }

                if (body != null && context.Response.StatusCode == 200)
                {
                    context.Response.ContentLength64 = body.Length;
                    context.Response.OutputStream.Write(body, 0, body.Length);
                }
            }
            finally
            {
                context.Response.Close();
            }
        }

        private static int FreePort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        #endregion
    }
}
