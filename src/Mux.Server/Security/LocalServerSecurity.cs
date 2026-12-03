namespace Mux.Server.Security
{
    using System;
    using System.Diagnostics;
    using System.Net;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Security;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// The local server's request gate, run before routing on every request: it assigns the request id, validates
    /// <c>Host</c> (DNS rebinding), applies CORS for listed origins only, and authenticates the request with exactly one
    /// scheme (an <c>Authorization: Bearer</c> key, the dashboard session cookie, or a WebSocket ticket on the upgrade),
    /// refusing sources that fail too often with <c>429</c>. It also owns the stores behind dashboard sign-in: bootstrap
    /// codes, sessions, and WebSocket tickets. Relayed Mux Cloud requests authenticate with the bearer key the tunnel
    /// forwarder adds, like any other bearer caller.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class LocalServerSecurity
    {
        #region Public-Members

        /// <summary>
        /// The request and response header carrying the request id.
        /// </summary>
        public const string RequestIdHeader = "X-Request-Id";

        /// <summary>
        /// Single-use dashboard bootstrap codes, valid 60 seconds.
        /// </summary>
        public OneTimeTokenStore BootstrapCodes { get; }

        /// <summary>
        /// Dashboard sessions behind the session cookie, valid 24 hours or until sign-out or a server restart.
        /// </summary>
        public OneTimeTokenStore Sessions { get; }

        /// <summary>
        /// Single-use WebSocket tickets, valid 30 seconds.
        /// </summary>
        public OneTimeTokenStore WebSocketTickets { get; }

        /// <summary>
        /// The per-source failed-authentication limiter.
        /// </summary>
        public FailedAuthLimiter FailedAuth { get; }

        /// <summary>
        /// The <c>Host</c> header validator.
        /// </summary>
        public HostValidator Hosts { get; }

        /// <summary>
        /// The browser origin policy (CORS and cookie use).
        /// </summary>
        public OriginPolicy Origins { get; }

        /// <summary>
        /// The server port (names the session cookie).
        /// </summary>
        public int Port { get; }

        /// <summary>
        /// Whether the server uses TLS.
        /// </summary>
        public bool Ssl { get; }

        #endregion

        #region Private-Members

        private static readonly JsonSerializerOptions _ErrorJson = new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
        private readonly string _ApiKey;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="settings">REST settings; <see cref="RestServerSettings.ApiKey"/> must be set.</param>
        /// <param name="logger">Optional log sink for configuration warnings.</param>
        /// <param name="failedAuth">Optional limiter; null uses 10 failures per 60 seconds.</param>
        /// <exception cref="ArgumentNullException">settings is null.</exception>
        /// <exception cref="ArgumentException">settings has no API key.</exception>
        public LocalServerSecurity(RestServerSettings settings, Action<string>? logger = null, FailedAuthLimiter? failedAuth = null)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (String.IsNullOrEmpty(settings.ApiKey)) throw new ArgumentException("The local server needs an API key; it never runs open.", nameof(settings));
            _ApiKey = settings.ApiKey;
            Port = settings.Port;
            Ssl = settings.Ssl;
            BootstrapCodes = new OneTimeTokenStore(TimeSpan.FromSeconds(60), 64);
            Sessions = new OneTimeTokenStore(TimeSpan.FromHours(24), 256);
            WebSocketTickets = new OneTimeTokenStore(TimeSpan.FromSeconds(30), 1024);
            FailedAuth = failedAuth ?? new FailedAuthLimiter();
            Hosts = new HostValidator(settings.Hostname, settings.Port, settings.Ssl);
            Origins = new OriginPolicy(settings.EffectiveAllowedOrigins(), settings.Ssl);
            if (String.Equals(settings.CorsAllowOrigin, "*", StringComparison.Ordinal))
            {
                logger?.Invoke("[MuxServer] rest.corsAllowOrigin \"*\" is ignored: CORS is closed unless rest.allowedOrigins lists an origin.");
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether a presented key equals the configured API key (constant time).
        /// </summary>
        /// <param name="presented">The presented key.</param>
        /// <returns>True on a match.</returns>
        public bool KeyMatches(string? presented)
        {
            return SecretComparer.Equal(presented, _ApiKey);
        }

        /// <summary>
        /// Issue a single-use dashboard bootstrap code. A host that runs this server (the tray, the desktop app,
        /// <c>mux serve --open</c>) puts it in the dashboard URL fragment; the page exchanges it for a session cookie.
        /// </summary>
        /// <returns>The code and its expiry.</returns>
        public IssuedToken IssueBootstrapCode()
        {
            return BootstrapCodes.Issue();
        }

        /// <summary>
        /// The pre-routing step. Deliberately not <c>async</c>: it sets <see cref="RequestIdScope.Current"/> on the
        /// caller's flow, which an <c>async</c> method would undo on return.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>A completed task, or the task sending a <c>400</c> or <c>429</c> that ends the request.</returns>
        public Task PreRoute(HttpContextBase ctx)
        {
            RequestState state = new RequestState { Activity = Activity.Current, RequestId = ResolveRequestId(ctx.Request.Headers[RequestIdHeader]) };
            ctx.Metadata = state;
            RequestIdScope.Current = state.RequestId;
            ctx.Response.Headers.Add(RequestIdHeader, state.RequestId);

            string? host = ctx.Request.Headers["Host"];
            if (!Hosts.IsAllowed(host)) return SendErrorAsync(ctx, 400, "InvalidHost", "The Host header does not name this server.");

            string? origin = ctx.Request.Headers["Origin"];
            ApplyCors(ctx, origin);
            return Authenticate(ctx, state, host, origin) ?? Task.CompletedTask;
        }

        /// <summary>
        /// Answer a CORS preflight: <c>204</c> with CORS headers for a listed origin, <c>403</c> otherwise.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>Task.</returns>
        public Task Preflight(HttpContextBase ctx)
        {
            string requestId = ResolveRequestId(ctx.Request.Headers[RequestIdHeader]);
            RequestIdScope.Current = requestId;
            ctx.Response.Headers.Add(RequestIdHeader, requestId);
            if (!Hosts.IsAllowed(ctx.Request.Headers["Host"])) return SendErrorAsync(ctx, 400, "InvalidHost", "The Host header does not name this server.");
            string? origin = ctx.Request.Headers["Origin"];
            if (!Origins.IsListed(origin)) return SendErrorAsync(ctx, 403, "Forbidden", "This origin is not allowed. List it in rest.allowedOrigins to allow cross-origin calls.");
            ApplyCors(ctx, origin);
            ctx.Response.StatusCode = 204;
            return ctx.Response.Send();
        }

        /// <summary>
        /// The request's state, set by <see cref="PreRoute"/>, or null when the request did not pass through it.
        /// </summary>
        /// <param name="ctx">The request; null returns null.</param>
        /// <returns>The state or null.</returns>
        public static RequestState? StateOf(HttpContextBase? ctx)
        {
            return ctx?.Metadata as RequestState;
        }

        /// <summary>
        /// The token of an <c>Authorization: Bearer</c> header, or null.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>The token or null.</returns>
        public static string? BearerOf(HttpContextBase ctx)
        {
            string? auth = ctx?.Request?.Headers?["Authorization"];
            if (String.IsNullOrEmpty(auth) || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return null;
            string token = auth.Substring("Bearer ".Length).Trim();
            return token.Length == 0 ? null : token;
        }

        /// <summary>
        /// The request's source address (the TCP peer), or empty.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>The address.</returns>
        public static string SourceOf(HttpContextBase ctx)
        {
            return ctx?.Request?.Source?.IpAddress ?? string.Empty;
        }

        /// <summary>
        /// Whether the request is a direct call from this machine: the TCP peer is a loopback address and the request
        /// did not come through the Mux Cloud relay.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>True for a direct loopback caller.</returns>
        public static bool IsDirectLoopback(HttpContextBase ctx)
        {
            if (RelayContext.IsRelayed(ctx)) return false;
            if (!IPAddress.TryParse(SourceOf(ctx), out IPAddress? address)) return false;
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            return IPAddress.IsLoopback(address);
        }

        /// <summary>
        /// Send a JSON error body (<see cref="ApiError"/>, carrying the request id) and end the request.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="status">HTTP status.</param>
        /// <param name="code">Error code.</param>
        /// <param name="message">Message.</param>
        /// <returns>The send task.</returns>
        public static Task SendErrorAsync(HttpContextBase ctx, int status, string code, string message)
        {
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json";
            ApiError error = new ApiError(code, message);
            if (error.RequestId == null) error.RequestId = StateOf(ctx)?.RequestId;
            return ctx.Response.Send(JsonSerializer.Serialize(error, _ErrorJson));
        }

        /// <summary>
        /// Send <c>429 Too Many Requests</c> with <c>Retry-After</c>.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="retryAfterSeconds">Seconds until the source may try again.</param>
        /// <returns>The send task.</returns>
        public static Task SendTooManyAsync(HttpContextBase ctx, int retryAfterSeconds)
        {
            ctx.Response.Headers.Add("Retry-After", retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return SendErrorAsync(ctx, 429, "TooManyRequests", "Too many failed authentication attempts from this address. Retry after " + retryAfterSeconds + " seconds.");
        }

        #endregion

        #region Private-Methods

        // Exactly one scheme decides: an Authorization header alone, else a ticket on a WebSocket upgrade, else the cookie.
        private Task? Authenticate(HttpContextBase ctx, RequestState state, string? host, string? origin)
        {
            string source = SourceOf(ctx);
            if (!String.IsNullOrEmpty(ctx.Request.Headers["Authorization"]))
            {
                int retry = FailedAuth.RetryAfterSeconds(source);
                if (retry > 0) return SendTooManyAsync(ctx, retry);
                if (KeyMatches(BearerOf(ctx))) Grant(state, AuthSchemeEnum.Bearer);
                else FailedAuth.RecordFailure(source);
                return null;
            }

            if (IsWebSocketUpgrade(ctx))
            {
                string? ticket = ctx.Request.Query?.Elements?["ticket"];
                if (String.IsNullOrEmpty(ticket) || !Origins.IsAcceptable(origin, host)) return null;
                int retry = FailedAuth.RetryAfterSeconds(source);
                if (retry > 0) return SendTooManyAsync(ctx, retry);
                if (WebSocketTickets.TryConsume(ticket)) Grant(state, AuthSchemeEnum.Ticket);
                else FailedAuth.RecordFailure(source);
                return null;
            }

            string? session = SessionCookie.Read(ctx.Request.Headers["Cookie"], Port);
            if (session != null && Origins.IsAcceptable(origin, host) && Sessions.IsValid(session)) Grant(state, AuthSchemeEnum.Session);
            return null;
        }

        private static void Grant(RequestState state, AuthSchemeEnum scheme)
        {
            state.Authenticated = true;
            state.Scheme = scheme;
        }

        private void ApplyCors(HttpContextBase ctx, string? origin)
        {
            if (!Origins.IsListed(origin)) return;
            ctx.Response.Headers.Add("Access-Control-Allow-Origin", origin!.Trim());
            ctx.Response.Headers.Add("Vary", "Origin");
            ctx.Response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE, OPTIONS, HEAD");
            ctx.Response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Authorization, X-Request-Id");
            ctx.Response.Headers.Add("Access-Control-Expose-Headers", "X-Request-Id, Retry-After");
        }

        private static bool IsWebSocketUpgrade(HttpContextBase ctx)
        {
            string? upgrade = ctx.Request.Headers["Upgrade"];
            return !String.IsNullOrEmpty(upgrade) && upgrade.Trim().Equals("websocket", StringComparison.OrdinalIgnoreCase);
        }

        // An inbound id is echoed when it is 1-128 letters, digits, '.', '_', ':', or '-'; otherwise a new one is minted.
        private static string ResolveRequestId(string? inbound)
        {
            if (!String.IsNullOrWhiteSpace(inbound))
            {
                string value = inbound.Trim();
                bool ok = value.Length <= 128;
                foreach (char c in value)
                {
                    if (!ok) break;
                    ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == ':' || c == '-';
                }

                if (ok) return value;
            }

            return "req_" + ApiKeyGenerator.GenerateToken(16);
        }

        #endregion
    }
}
