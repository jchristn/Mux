namespace Mux.Server
{
    using System;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Server.Security;

    /// <summary>
    /// Builds dashboard URLs that open already signed in: the URL fragment carries a single-use bootstrap code (valid 60
    /// seconds) that the page exchanges for its session cookie. A fragment never reaches the server or its logs. Used by
    /// <c>mux serve --open</c>, the tray agent, and the desktop app.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class DashboardLaunch
    {
        #region Public-Methods

        /// <summary>
        /// Build a dashboard URL for a base URL, a bootstrap code, and an optional view.
        /// </summary>
        /// <param name="baseUrl">Server base URL, for example <c>http://127.0.0.1:8710</c>.</param>
        /// <param name="code">The bootstrap code.</param>
        /// <param name="view">Optional view fragment, for example <c>#settings</c> or <c>settings</c>; null or empty for home.</param>
        /// <returns>For example <c>http://127.0.0.1:8710/dashboard#settings&amp;code=...</c>.</returns>
        /// <exception cref="ArgumentNullException">baseUrl or code is null.</exception>
        public static string BuildUrl(string baseUrl, string code, string? view)
        {
            if (baseUrl == null) throw new ArgumentNullException(nameof(baseUrl));
            if (code == null) throw new ArgumentNullException(nameof(code));
            string fragment = (view ?? string.Empty).TrimStart('#');
            return baseUrl.TrimEnd('/') + "/dashboard#" + (fragment.Length > 0 ? fragment + "&" : string.Empty) + "code=" + Uri.EscapeDataString(code);
        }

        /// <summary>
        /// Build a signed-in dashboard URL for a server running in this process.
        /// </summary>
        /// <param name="server">The running server.</param>
        /// <param name="view">Optional view fragment; null or empty for home.</param>
        /// <returns>The URL. A server bound to every interface is addressed on <c>127.0.0.1</c>.</returns>
        /// <exception cref="ArgumentNullException">server is null.</exception>
        public static string CreateUrl(MuxServer server, string? view)
        {
            if (server == null) throw new ArgumentNullException(nameof(server));
            IssuedToken code = server.Security.IssueBootstrapCode();
            return BuildUrl(BrowserBaseUrl(server), code.Value, view);
        }

        /// <summary>
        /// Ask a server in another process for a bootstrap code (<c>POST /v3.0/api/bootstrap-codes</c> with the API key)
        /// and build a signed-in dashboard URL. Returns the plain dashboard URL, which shows the sign-in screen, when the
        /// server cannot be reached or refuses the key.
        /// </summary>
        /// <param name="baseUrl">Server base URL.</param>
        /// <param name="apiKey">The server's API key; null or empty skips the request.</param>
        /// <param name="view">Optional view fragment; null or empty for home.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The URL.</returns>
        /// <exception cref="ArgumentNullException">baseUrl is null.</exception>
        public static async Task<string> RequestUrlAsync(string baseUrl, string? apiKey, string? view, CancellationToken token)
        {
            if (baseUrl == null) throw new ArgumentNullException(nameof(baseUrl));
            string fragment = (view ?? string.Empty).TrimStart('#');
            string plain = baseUrl.TrimEnd('/') + "/dashboard" + (fragment.Length > 0 ? "#" + fragment : string.Empty);
            if (String.IsNullOrEmpty(apiKey)) return plain;
            try
            {
                using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + "/v3.0/api/bootstrap-codes");
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
                using HttpResponseMessage response = await http.SendAsync(request, token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return plain;
                string json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("code", out JsonElement code) || code.ValueKind != JsonValueKind.String) return plain;
                return BuildUrl(baseUrl, code.GetString() ?? string.Empty, view);
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is JsonException || e is InvalidOperationException || e is UriFormatException)
            {
                return plain;
            }
        }

        #endregion

        #region Private-Methods

        private static string BrowserBaseUrl(MuxServer server)
        {
            string host = server.Settings.Hostname.Trim();
            bool wildcard = host == "0.0.0.0" || host == "::" || host == "[::]" || host == "*" || host == "+";
            return wildcard ? server.LoopbackUrl : server.BaseUrl;
        }

        #endregion
    }
}
