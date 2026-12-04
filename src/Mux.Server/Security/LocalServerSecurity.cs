namespace Mux.Server.Security
{
    using System;
    using System.Collections.Specialized;
    using System.Diagnostics;
    using System.Net;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Security;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;
    using WatsonWebserver.Core.Routing;

    /// <summary>
    /// The local server's request gate. Before routing it builds the typed <see cref="RequestContext"/>, assigns the
    /// request and correlation ids, validates <c>Host</c> (DNS rebinding), applies CORS for listed origins only, and
    /// answers <c>/v1.0</c> paths with <c>426</c>. In Watson's <c>AuthenticateRequest</c> hook it authenticates the
    /// request with exactly one scheme (an <c>Authorization: Bearer</c> key, the dashboard session cookie, or a WebSocket
    /// ticket on the upgrade), refusing sources that fail too often with <c>429</c> and anonymous calls to
    /// PostAuthentication routes with <c>401</c>. It also owns the stores behind dashboard sign-in: bootstrap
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
        /// The request and response header carrying the correlation id.
        /// </summary>
        public const string CorrelationIdHeader = "X-Correlation-Id";

        /// <summary>
        /// Path prefix of the 2.x API, answered with <c>426</c> in the 2.x error shape (D27).
        /// </summary>
        public const string LegacyPrefix = "/v1.0/";

        /// <summary>
        /// Message in the <c>426</c> answer to <c>/v1.0</c> requests.
        /// </summary>
        public const string LegacyMessage = "This mux server speaks the 3.0 API (/v3.0). Update the client: the VS Code extension, the Mux Cloud app, or your scripts (see docs/MIGRATING_TO_3.0.md at https://github.com/jchristn/Mux).";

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
        /// The pre-routing step: build the <see cref="RequestContext"/>, stamp <c>X-Request-Id</c> and
        /// <c>X-Correlation-Id</c>, validate <c>Host</c>, apply CORS for listed origins, and answer <c>/v1.0</c> paths with
        /// <c>426</c> in the 2.x error shape (D27). Authentication happens later, in <see cref="AuthenticateRequest"/>.
        /// Deliberately not <c>async</c>: it sets <see cref="RequestIdScope.Current"/> on the caller's flow, which an
        /// <c>async</c> method would undo on return.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>A completed task, or the task sending a <c>400</c> or <c>426</c> that ends the request.</returns>
        public Task PreRoute(HttpContextBase ctx)
        {
            RequestContext state = new RequestContext
            {
                Activity = Activity.Current,
                RequestId = ResolveRequestId(ctx.Request.Headers[RequestIdHeader]),
                ReceivedUtc = DateTime.UtcNow,
                SourceAddress = SourceOf(ctx),
                IsRelayed = RelayContext.IsRelayed(ctx),
                RelayBasePath = RelayContext.GetBasePath(ctx)
            };
            string? correlation = ctx.Request.Headers[CorrelationIdHeader];
            state.CorrelationId = IsWellFormedId(correlation) ? correlation!.Trim() : state.RequestId;
            ctx.Metadata = state;
            RequestIdScope.Current = state.RequestId;
            ctx.Response.Headers.Add(RequestIdHeader, state.RequestId);
            ctx.Response.Headers.Add(CorrelationIdHeader, state.CorrelationId);

            string? host = ctx.Request.Headers["Host"];
            if (!Hosts.IsAllowed(host)) return SendErrorAsync(ctx, 400, ErrorCodes.InvalidHost, "The Host header does not name this server.");

            ApplyCors(ctx, ctx.Request.Headers["Origin"]);
            string path = ctx.Request.Url?.RawWithoutQuery ?? "/";
            if (path.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase)) return SendLegacyUpgradeAsync(ctx);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Watson's <c>AuthenticateRequest</c> hook, run after the anonymous (PreAuthentication) routes. Resolves exactly
        /// one credential (an <c>Authorization: Bearer</c> key, else a ticket on a WebSocket upgrade, else the dashboard
        /// session cookie) into the request's <see cref="RequestContext"/> principal, refusing a source that fails too
        /// often with <c>429</c>. An unauthenticated request that matches a PostAuthentication route gets <c>401</c>; a
        /// WebSocket upgrade is left to the bridge, which closes it with an error frame, and unknown paths fall through to
        /// the default route (<c>404</c>, or the dashboard page).
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="postAuthentication">The PostAuthentication route table.</param>
        /// <returns>Task.</returns>
        public Task AuthenticateRequest(HttpContextBase ctx, RoutingGroup postAuthentication)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            RequestContext state = StateOf(ctx) ?? new RequestContext { RequestId = ResolveRequestId(null), SourceAddress = SourceOf(ctx), IsRelayed = RelayContext.IsRelayed(ctx) };
            if (ctx.Metadata == null) ctx.Metadata = state;
            if (!String.IsNullOrEmpty(state.RequestId)) RequestIdScope.Current = state.RequestId;
            state.AuthenticationResolved = true;
            Task? refused = Authenticate(ctx, state, ctx.Request.Headers["Host"], ctx.Request.Headers["Origin"]);
            AuthTelemetry.RecordAuthentication(ctx, state, Port);
            if (refused != null) return refused;
            if (state.Authenticated || IsWebSocketUpgrade(ctx)) return Task.CompletedTask;
            if (postAuthentication == null || !MatchesRoute(postAuthentication, ctx)) return Task.CompletedTask;
            return SendErrorAsync(ctx, 401, ErrorCodes.Unauthorized, "Authentication required. Send the API key as a bearer token or sign in at POST /v3.0/api/session.");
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
            if (!Hosts.IsAllowed(ctx.Request.Headers["Host"])) return SendErrorAsync(ctx, 400, ErrorCodes.InvalidHost, "The Host header does not name this server.");
            string? origin = ctx.Request.Headers["Origin"];
            if (!Origins.IsListed(origin))
            {
                if (ctx.Metadata == null) ctx.Metadata = new RequestContext { RequestId = requestId, SourceAddress = SourceOf(ctx) };
                AuthTelemetry.SetDenialReason(ctx, Mux.Core.Observability.MuxAuthTelemetry.ReasonOriginNotAllowed);
                return SendErrorAsync(ctx, 403, ErrorCodes.OriginNotAllowed, "This origin is not allowed. List it in rest.allowedOrigins to allow cross-origin calls.");
            }

            ApplyCors(ctx, origin);
            ctx.Response.StatusCode = 204;
            return ctx.Response.Send();
        }

        /// <summary>
        /// The request's context, set by <see cref="PreRoute"/>, or null when the request did not pass through it.
        /// </summary>
        /// <param name="ctx">The request; null returns null.</param>
        /// <returns>The state or null.</returns>
        public static RequestContext? StateOf(HttpContextBase? ctx)
        {
            return ctx?.Metadata as RequestContext;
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
        /// Send an <see cref="ErrorResponse"/> carrying the request id and end the request.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="status">HTTP status.</param>
        /// <param name="code">Stable code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message.</param>
        /// <returns>The send task.</returns>
        public static Task SendErrorAsync(HttpContextBase ctx, int status, string code, string message)
        {
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ErrorResponse error = new ErrorResponse { Code = code, Message = message, RequestId = StateOf(ctx)?.RequestId ?? RequestIdScope.Current };
            ErrorLocalizer.Apply(ctx, error);
            return ctx.Response.Send(ServerJson.Serialize(error));
        }

        /// <summary>
        /// Send <c>429 Too Many Requests</c> with <c>Retry-After</c>.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="retryAfterSeconds">Seconds until the source may try again.</param>
        /// <returns>The send task.</returns>
        public static Task SendTooManyAsync(HttpContextBase ctx, int retryAfterSeconds)
        {
            RateLimitedException limited = new RateLimitedException(retryAfterSeconds);
            ctx.Response.Headers.Add("Retry-After", limited.RetryAfterSeconds!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ctx.Response.StatusCode = 429;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            return ctx.Response.Send(ServerJson.Serialize(ErrorMapper.ToResponse(limited, StateOf(ctx)?.RequestId ?? RequestIdScope.Current)));
        }

        #endregion

        #region Private-Methods

        // Exactly one scheme decides: an Authorization header alone, else a ticket on a WebSocket upgrade, else the cookie.
        private Task? Authenticate(HttpContextBase ctx, RequestContext state, string? host, string? origin)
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

        private static void Grant(RequestContext state, AuthSchemeEnum scheme)
        {
            state.Authenticated = true;
            state.Scheme = scheme;
            state.Principal = state.IsRelayed ? PrincipalKindEnum.CloudRelay : PrincipalKindEnum.LocalKey;
        }

        private static bool MatchesRoute(RoutingGroup group, HttpContextBase ctx)
        {
            string path = ctx.Request.Url?.RawWithoutQuery ?? "/";
            if (group.Static != null && group.Static.Match(ctx.Request.Method, path, out StaticRoute _) != null) return true;
            return group.Parameter != null && group.Parameter.Match(ctx.Request.Method, path, out NameValueCollection _, out ParameterRoute _) != null;
        }

        private static Task SendLegacyUpgradeAsync(HttpContextBase ctx)
        {
            ctx.Response.StatusCode = 426;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            LegacyErrorResponse body = new LegacyErrorResponse { Error = ErrorCodes.ClientUpgradeRequired, Message = LegacyMessage };
            return ctx.Response.Send(ServerJson.Serialize(body));
        }

        private void ApplyCors(HttpContextBase ctx, string? origin)
        {
            if (!Origins.IsListed(origin)) return;
            ctx.Response.Headers.Add("Access-Control-Allow-Origin", origin!.Trim());
            ctx.Response.Headers.Add("Vary", "Origin");
            ctx.Response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE, OPTIONS, HEAD");
            ctx.Response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Authorization, If-Match, X-Request-Id, X-Correlation-Id");
            ctx.Response.Headers.Add("Access-Control-Expose-Headers", "X-Request-Id, X-Correlation-Id, Retry-After, ETag");
        }

        private static bool IsWebSocketUpgrade(HttpContextBase ctx)
        {
            string? upgrade = ctx.Request.Headers["Upgrade"];
            return !String.IsNullOrEmpty(upgrade) && upgrade.Trim().Equals("websocket", StringComparison.OrdinalIgnoreCase);
        }

        // An inbound id is echoed when it is 1-128 letters, digits, '.', '_', ':', or '-'; otherwise a new one is minted.
        private static string ResolveRequestId(string? inbound)
        {
            return IsWellFormedId(inbound) ? inbound!.Trim() : "req_" + ApiKeyGenerator.GenerateToken(16);
        }

        private static bool IsWellFormedId(string? inbound)
        {
            if (String.IsNullOrWhiteSpace(inbound)) return false;
            string value = inbound.Trim();
            if (value.Length > 128) return false;
            foreach (char c in value)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == ':' || c == '-';
                if (!ok) return false;
            }

            return true;
        }

        #endregion
    }
}
