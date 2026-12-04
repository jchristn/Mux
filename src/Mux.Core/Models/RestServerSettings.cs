namespace Mux.Core.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Configuration for the optional local REST server and system-tray agent. The server is opt-in: a plain
    /// interactive or headless run never starts it. It is started only by <c>mux serve</c> or the tray agent,
    /// and binds to loopback by default. See <c>docs/REST_API.md</c>.
    /// </summary>
    public class RestServerSettings
    {
        #region Private-Members

        private string _Hostname = "127.0.0.1";
        private int _Port = 8710;
        private bool _Ssl = false;
        private string? _ApiKey = null;
        private string _CorsAllowOrigin = string.Empty;
        private List<string> _AllowedOrigins = new List<string>();
        private RequestHistorySettings _RequestHistory = new RequestHistorySettings();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="RestServerSettings"/> class with default values.
        /// </summary>
        public RestServerSettings()
        {
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// The hostname the server binds to. Defaults to <c>127.0.0.1</c> (loopback). Pinning IPv4 loopback
        /// avoids the Windows <c>localhost</c>/IPv6 first-resolution latency.
        /// </summary>
        [JsonPropertyName("hostname")]
        public string Hostname
        {
            get => _Hostname;
            set => _Hostname = string.IsNullOrWhiteSpace(value) ? "127.0.0.1" : value;
        }

        /// <summary>
        /// The TCP port the server binds to. Clamped to the range 1-65535. Defaults to 8710.
        /// </summary>
        [JsonPropertyName("port")]
        public int Port
        {
            get => _Port;
            set => _Port = Math.Clamp(value, 1, 65535);
        }

        /// <summary>
        /// Whether the server binds with SSL. Defaults to false (loopback plaintext).
        /// </summary>
        [JsonPropertyName("ssl")]
        public bool Ssl
        {
            get => _Ssl;
            set => _Ssl = value;
        }

        /// <summary>
        /// The API key required on requests (as a bearer token: <c>Authorization: Bearer &lt;key&gt;</c>).
        /// When null or blank, <c>mux serve</c> auto-generates one on first start and persists it. Supports a
        /// literal value or a <c>${VAR}</c> environment reference.
        /// </summary>
        [JsonPropertyName("apiKey")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ApiKey
        {
            get => _ApiKey;
            set => _ApiKey = string.IsNullOrWhiteSpace(value) ? null : value;
        }

        /// <summary>
        /// Browser origins (for example <c>https://tools.example.test</c>) allowed to call the API cross-origin. CORS is
        /// closed by default: the list is empty, the dashboard is same-origin, and the VS Code extension and the Mux
        /// Cloud forwarder are not browsers. A request whose <c>Origin</c> is listed gets
        /// <c>Access-Control-Allow-Origin</c> set to that origin; <c>*</c> is never honored. Null becomes empty.
        /// </summary>
        [JsonPropertyName("allowedOrigins")]
        public List<string> AllowedOrigins
        {
            get => _AllowedOrigins;
            set => _AllowedOrigins = value ?? new List<string>();
        }

        /// <summary>
        /// Deprecated single allowed origin, kept so settings files written by earlier versions still load. A value
        /// other than <c>*</c> is treated as one more entry of <see cref="AllowedOrigins"/>; <c>*</c> (the old default)
        /// is ignored, so CORS stays closed. Defaults to empty. Use <see cref="AllowedOrigins"/> instead.
        /// </summary>
        [JsonPropertyName("corsAllowOrigin")]
        public string CorsAllowOrigin
        {
            get => _CorsAllowOrigin;
            set => _CorsAllowOrigin = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }

        /// <summary>
        /// Request history recorded in <c>requests.db</c> (see <see cref="RequestHistorySettings"/>). Null becomes the
        /// defaults.
        /// </summary>
        [JsonPropertyName("requestHistory")]
        public RequestHistorySettings RequestHistory
        {
            get => _RequestHistory;
            set => _RequestHistory = value ?? new RequestHistorySettings();
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The effective list of allowed cross-origin browser origins: <see cref="AllowedOrigins"/> plus
        /// <see cref="CorsAllowOrigin"/> when it names an origin. Blank entries and <c>*</c> are dropped; trailing
        /// slashes are trimmed.
        /// </summary>
        /// <returns>A new list; never null.</returns>
        public List<string> EffectiveAllowedOrigins()
        {
            List<string> result = new List<string>();
            List<string> candidates = new List<string>(_AllowedOrigins);
            candidates.Add(_CorsAllowOrigin);
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                string origin = candidate.Trim().TrimEnd('/');
                if (origin.Length == 0 || origin == "*") continue;
                if (!result.Exists(o => string.Equals(o, origin, StringComparison.OrdinalIgnoreCase))) result.Add(origin);
            }

            return result;
        }

        #endregion
    }
}
