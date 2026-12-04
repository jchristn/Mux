namespace Mux.Server.Routes
{
    using System;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using Mux.Server.Security;
    using WatsonWebserver.Core;

    /// <summary>
    /// Sign-in routes for the local server. <c>POST /v3.0/api/session</c> exchanges a bootstrap code or the typed API
    /// key for the dashboard's <c>HttpOnly</c>, <c>SameSite=Strict</c> session cookie; <c>GET</c> reports how the caller
    /// is authenticated; <c>DELETE</c> signs out. <c>POST /v3.0/api/bootstrap-codes</c> lets an authenticated host open
    /// the dashboard signed in, <c>POST /v3.0/api/ws-tickets</c> issues single-use WebSocket tickets so a browser never
    /// puts a credential in a WebSocket URL, and <c>GET /v3.0/api/auth/context</c> reports the caller's principal and
    /// remote policy.
    /// </summary>
    public sealed class AuthRoutes
    {
        #region Private-Members

        private readonly LocalServerSecurity _Security;
        private readonly CloudRoutePolicy? _Policy;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="security">The server's request gate and sign-in stores.</param>
        /// <param name="policy">The remote tool-approval policy, or null to report approvals as allowed.</param>
        /// <exception cref="ArgumentNullException">security is null.</exception>
        public AuthRoutes(LocalServerSecurity security, CloudRoutePolicy? policy = null)
        {
            _Security = security ?? throw new ArgumentNullException(nameof(security));
            _Policy = policy;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.AddAnonymous(HttpMethod.POST, "/v3.0/api/session", RouteOperationEnum.Admin, Documentation.AuthApiDoc.SessionCreate, SignInAsync);
            routes.Add(HttpMethod.GET, "/v3.0/api/session", RouteOperationEnum.Read, Documentation.AuthApiDoc.SessionGet, GetSessionAsync);
            routes.AddAnonymous(HttpMethod.DELETE, "/v3.0/api/session", RouteOperationEnum.Admin, Documentation.AuthApiDoc.SessionDelete, SignOutAsync);
            routes.Add(HttpMethod.POST, "/v3.0/api/bootstrap-codes", RouteOperationEnum.Admin, Documentation.AuthApiDoc.BootstrapCodeCreate, BootstrapCodeAsync);
            routes.Add(HttpMethod.POST, "/v3.0/api/ws-tickets", RouteOperationEnum.Admin, Documentation.AuthApiDoc.WebSocketTicketCreate, TicketAsync);
            routes.Add(HttpMethod.GET, "/v3.0/api/auth/context", RouteOperationEnum.Read, Documentation.AuthApiDoc.ContextGet, ContextAsync);
        }

        #endregion

        #region Private-Methods

        private Task SignInAsync(HttpContextBase ctx)
        {
            // A cross-site page could otherwise post guesses from the user's browser and lock out this machine.
            if (!_Security.Origins.IsAcceptable(ctx.Request.Headers["Origin"], ctx.Request.Headers["Host"]))
            {
                throw new AccessDeniedException(ErrorCodes.OriginNotAllowed, "Sign-in is accepted only from this server's own pages or a listed origin.");
            }

            string source = LocalServerSecurity.SourceOf(ctx);
            int retry = _Security.FailedAuth.RetryAfterSeconds(source);
            if (retry > 0) throw new RateLimitedException(retry);

            SessionSignInRequestDto body = Api.ReadJson<SessionSignInRequestDto>(ctx);
            bool hasCode = !String.IsNullOrWhiteSpace(body.BootstrapCode);
            bool hasKey = !String.IsNullOrWhiteSpace(body.ApiKey);
            if (hasCode == hasKey) throw InvalidInputException.ForField("bootstrapCode", "ExactlyOne", "Send exactly one of 'bootstrapCode' or 'apiKey'.");

            bool ok = hasCode ? _Security.BootstrapCodes.TryConsume(body.BootstrapCode!.Trim()) : _Security.KeyMatches(body.ApiKey!.Trim());
            if (!ok)
            {
                _Security.FailedAuth.RecordFailure(source);
                throw new AuthenticationRequiredException(hasCode ? "The bootstrap code is unknown, already used, or expired." : "The API key was not accepted.");
            }

            IssuedToken session = _Security.Sessions.Issue();
            ctx.Response.Headers.Add("Set-Cookie", SessionCookie.Build(_Security.Port, session.Value, _Security.Ssl));
            return Api.OkAsync(ctx, new AuthSessionDto { Scheme = SchemeName(AuthSchemeEnum.Session), ExpiresUtc = session.ExpiresUtc });
        }

        private Task GetSessionAsync(HttpContextBase ctx)
        {
            RequestContext rc = Api.Context(ctx);
            return Api.OkAsync(ctx, new AuthSessionDto { Scheme = SchemeName(rc.Scheme) });
        }

        private Task SignOutAsync(HttpContextBase ctx)
        {
            // Sign-out is anonymous (a stale cookie must still clear), so record the scheme here for the audit log.
            string? session = SessionCookie.Read(ctx.Request.Headers["Cookie"], _Security.Port);
            RequestContext? rc = LocalServerSecurity.StateOf(ctx);
            if (rc != null && session != null && _Security.Sessions.IsValid(session))
            {
                rc.Authenticated = true;
                rc.Scheme = AuthSchemeEnum.Session;
                rc.Principal = rc.IsRelayed ? PrincipalKindEnum.CloudRelay : PrincipalKindEnum.LocalKey;
            }
            _Security.Sessions.Revoke(session);
            ctx.Response.Headers.Add("Set-Cookie", SessionCookie.Clear(_Security.Port, _Security.Ssl));
            return Api.OkAsync(ctx, new AuthSessionDto { Authenticated = false, Scheme = SchemeName(AuthSchemeEnum.None) });
        }

        private Task BootstrapCodeAsync(HttpContextBase ctx)
        {
            IssuedToken code = _Security.IssueBootstrapCode();
            return Api.CreatedAsync(ctx, new BootstrapCodeDto { Code = code.Value, ExpiresUtc = code.ExpiresUtc, DashboardPath = "/dashboard#code=" + code.Value });
        }

        private Task TicketAsync(HttpContextBase ctx)
        {
            IssuedToken ticket = _Security.WebSocketTickets.Issue();
            return Api.CreatedAsync(ctx, new WebSocketTicketDto { Ticket = ticket.Value, ExpiresUtc = ticket.ExpiresUtc });
        }

        private Task ContextAsync(HttpContextBase ctx)
        {
            RequestContext rc = Api.Context(ctx);
            AuthContextDto dto = new AuthContextDto
            {
                Principal = rc.Principal == PrincipalKindEnum.CloudRelay ? "cloudRelay" : "localKey",
                Scheme = SchemeName(rc.Scheme),
                Relayed = rc.IsRelayed,
                RelayBasePath = String.IsNullOrEmpty(rc.RelayBasePath) ? null : rc.RelayBasePath,
                ToolApprovalAllowed = _Policy == null || _Policy.AllowsApprovalDecision(rc.IsRelayed),
                RequestId = rc.RequestId
            };
            return Api.OkAsync(ctx, dto);
        }

        private static string SchemeName(AuthSchemeEnum scheme)
        {
            return scheme.ToString().ToLowerInvariant();
        }

        #endregion
    }
}
