namespace Mux.Server.Routes
{
    using System;
    using System.Globalization;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Server.Models;
    using Mux.Server.Security;
    using WatsonWebserver;
    using WatsonWebserver.Core;

    /// <summary>
    /// Sign-in routes for the local server. <c>POST /v3.0/api/session</c> exchanges a bootstrap code or the typed API
    /// key for the dashboard's <c>HttpOnly</c>, <c>SameSite=Strict</c> session cookie; <c>GET</c> reports how the caller
    /// is authenticated; <c>DELETE</c> signs out. <c>POST /v3.0/api/bootstrap-codes</c> lets an authenticated host open
    /// the dashboard signed in, and <c>POST /v3.0/api/ws-tickets</c> issues single-use WebSocket tickets so a browser never
    /// puts a credential in a WebSocket URL.
    /// </summary>
    public sealed class AuthRoutes
    {
        #region Private-Members

        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        private readonly LocalServerSecurity _Security;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="security">The server's request gate and sign-in stores.</param>
        /// <exception cref="ArgumentNullException">security is null.</exception>
        public AuthRoutes(LocalServerSecurity security)
        {
            _Security = security ?? throw new ArgumentNullException(nameof(security));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="app">Watson webserver.</param>
        /// <exception cref="ArgumentNullException">app is null.</exception>
        public void Register(Webserver app)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));

            app.Post("/v3.0/api/session", async (req) =>
            {
                object result = SignIn(req.Http);
                return await Task.FromResult(result).ConfigureAwait(false);
            }, Documentation.AuthApiDoc.SessionCreate);

            app.Get("/v3.0/api/session", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, null)) return (object)new ApiError("Unauthorized", "Authentication required.");
                RequestState? state = LocalServerSecurity.StateOf(req.Http);
                req.Http.Response.StatusCode = 200;
                AuthSessionDto dto = new AuthSessionDto { Scheme = SchemeName(state?.Scheme ?? AuthSchemeEnum.None) };
                return await Task.FromResult<object>(dto).ConfigureAwait(false);
            }, Documentation.AuthApiDoc.SessionGet);

            app.Delete("/v3.0/api/session", async (req) =>
            {
                _Security.Sessions.Revoke(SessionCookie.Read(req.Http.Request.Headers["Cookie"], _Security.Port));
                req.Http.Response.Headers.Add("Set-Cookie", SessionCookie.Clear(_Security.Port, _Security.Ssl));
                req.Http.Response.StatusCode = 200;
                AuthSessionDto dto = new AuthSessionDto { Authenticated = false, Scheme = SchemeName(AuthSchemeEnum.None) };
                return await Task.FromResult<object>(dto).ConfigureAwait(false);
            }, Documentation.AuthApiDoc.SessionDelete);

            app.Post("/v3.0/api/bootstrap-codes", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, null)) return (object)new ApiError("Unauthorized", "Authentication required.");
                IssuedToken code = _Security.IssueBootstrapCode();
                req.Http.Response.StatusCode = 201;
                BootstrapCodeDto dto = new BootstrapCodeDto { Code = code.Value, ExpiresUtc = code.ExpiresUtc, DashboardPath = "/dashboard#code=" + code.Value };
                return await Task.FromResult<object>(dto).ConfigureAwait(false);
            }, Documentation.AuthApiDoc.BootstrapCodeCreate);

            app.Post("/v3.0/api/ws-tickets", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, null)) return (object)new ApiError("Unauthorized", "Authentication required.");
                IssuedToken ticket = _Security.WebSocketTickets.Issue();
                req.Http.Response.StatusCode = 201;
                WebSocketTicketDto dto = new WebSocketTicketDto { Ticket = ticket.Value, ExpiresUtc = ticket.ExpiresUtc };
                return await Task.FromResult<object>(dto).ConfigureAwait(false);
            }, Documentation.AuthApiDoc.WebSocketTicketCreate);
        }

        #endregion

        #region Private-Methods

        private object SignIn(HttpContextBase ctx)
        {
            // A cross-site page could otherwise post guesses from the user's browser and lock out this machine.
            if (!_Security.Origins.IsAcceptable(ctx.Request.Headers["Origin"], ctx.Request.Headers["Host"]))
            {
                ctx.Response.StatusCode = 403;
                return new ApiError("Forbidden", "Sign-in is accepted only from this server's own pages or a listed origin.");
            }

            string source = LocalServerSecurity.SourceOf(ctx);
            int retry = _Security.FailedAuth.RetryAfterSeconds(source);
            if (retry > 0)
            {
                ctx.Response.Headers.Add("Retry-After", retry.ToString(CultureInfo.InvariantCulture));
                ctx.Response.StatusCode = 429;
                return new ApiError("TooManyRequests", "Too many failed authentication attempts from this address. Retry after " + retry + " seconds.");
            }

            SessionSignInRequestDto? body;
            try
            {
                body = JsonSerializer.Deserialize<SessionSignInRequestDto>(ctx.Request.DataAsString ?? string.Empty, _JsonOptions);
            }
            catch (JsonException)
            {
                body = null;
            }

            bool hasCode = !String.IsNullOrWhiteSpace(body?.BootstrapCode);
            bool hasKey = !String.IsNullOrWhiteSpace(body?.ApiKey);
            if (body == null || hasCode == hasKey)
            {
                ctx.Response.StatusCode = 400;
                return new ApiError("BadRequest", "Send exactly one of 'BootstrapCode' or 'ApiKey'.");
            }

            bool ok = hasCode ? _Security.BootstrapCodes.TryConsume(body.BootstrapCode!.Trim()) : _Security.KeyMatches(body.ApiKey!.Trim());
            if (!ok)
            {
                _Security.FailedAuth.RecordFailure(source);
                ctx.Response.StatusCode = 401;
                return new ApiError("Unauthorized", hasCode ? "The bootstrap code is unknown, already used, or expired." : "The API key was not accepted.");
            }

            IssuedToken session = _Security.Sessions.Issue();
            ctx.Response.Headers.Add("Set-Cookie", SessionCookie.Build(_Security.Port, session.Value, _Security.Ssl));
            ctx.Response.StatusCode = 200;
            return new AuthSessionDto { Scheme = SchemeName(AuthSchemeEnum.Session), ExpiresUtc = session.ExpiresUtc };
        }

        private static string SchemeName(AuthSchemeEnum scheme)
        {
            return scheme.ToString().ToLowerInvariant();
        }

        #endregion
    }
}
