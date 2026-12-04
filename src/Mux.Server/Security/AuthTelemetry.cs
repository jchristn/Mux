namespace Mux.Server.Security
{
    using System;
    using Mux.Core.Observability;
    using Mux.Server.Exceptions;
    using WatsonWebserver.Core;

    /// <summary>
    /// Feeds the local server's authentication and authorization decisions into <see cref="MuxAuthTelemetry"/> (audit row
    /// AUTH-12). The <c>AuthenticateRequest</c> hook reports every decision it makes; a step that refuses a request names
    /// the reason on the request's <see cref="RequestContext"/>, and the post-routing step counts every 401, 403, and 429
    /// answer once, by that reason or by its status. Refusals that are not an HTTP status (WebSocket frames) are counted
    /// where they happen through <see cref="Deny(string)"/>.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class AuthTelemetry
    {
        #region Public-Methods

        /// <summary>
        /// Record the authentication decision for a request whose hook has run. Never throws.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="state">Its context, after authentication.</param>
        /// <param name="port">The server port (names the session cookie).</param>
        public static void RecordAuthentication(HttpContextBase ctx, RequestContext state, int port)
        {
            try
            {
                if (ctx == null || state == null) return;
                if (state.Authenticated)
                {
                    MuxAuthTelemetry.RecordRequest(SchemeLabel(state.Scheme), MuxAuthTelemetry.ResultSuccess);
                    return;
                }

                string presented = PresentedScheme(ctx, port);
                MuxAuthTelemetry.RecordRequest(presented, presented == MuxAuthTelemetry.SchemeNone ? MuxAuthTelemetry.ResultAnonymous : MuxAuthTelemetry.ResultFailure);
            }
            catch (Exception)
            {
                // Best-effort telemetry.
            }
        }

        /// <summary>
        /// Name the reason a request is being refused; the post-routing step counts it. A later call replaces an earlier one.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="reason">A <see cref="MuxAuthTelemetry"/> <c>Reason</c> constant.</param>
        public static void SetDenialReason(HttpContextBase ctx, string reason)
        {
            RequestContext? state = LocalServerSecurity.StateOf(ctx);
            if (state != null) state.DenialReason = reason;
        }

        /// <summary>
        /// Count a refusal that is not an HTTP status, for example a WebSocket error frame. Never throws.
        /// </summary>
        /// <param name="reason">A <see cref="MuxAuthTelemetry"/> <c>Reason</c> constant.</param>
        public static void Deny(string reason)
        {
            MuxAuthTelemetry.RecordDenial(reason);
        }

        /// <summary>
        /// The post-routing step: count a 401, 403, or 429 answer as one denial, by the reason a refusing step named or
        /// else by its status. Other statuses, including a WebSocket upgrade, are not counted. Never throws.
        /// </summary>
        /// <param name="ctx">The finished request.</param>
        public static void RecordResponse(HttpContextBase ctx)
        {
            try
            {
                int status = ctx?.Response?.StatusCode ?? 0;
                if (status != 401 && status != 403 && status != 429) return;
                string? named = LocalServerSecurity.StateOf(ctx)?.DenialReason;
                MuxAuthTelemetry.RecordDenial(!String.IsNullOrEmpty(named) ? named : ReasonForStatus(status));
            }
            catch (Exception)
            {
                // Best-effort telemetry.
            }
        }

        /// <summary>
        /// The denial reason for a refusal status with no named reason.
        /// </summary>
        /// <param name="status">401, 403, or 429.</param>
        /// <returns>The reason label.</returns>
        public static string ReasonForStatus(int status)
        {
            if (status == 401) return MuxAuthTelemetry.ReasonUnauthenticated;
            if (status == 429) return MuxAuthTelemetry.ReasonRateLimited;
            return MuxAuthTelemetry.ReasonForbidden;
        }

        /// <summary>
        /// The denial reason for an <see cref="AccessDeniedException"/>: its own reason when it is a known one, the origin
        /// reason for <see cref="ErrorCodes.OriginNotAllowed"/>, else <see cref="MuxAuthTelemetry.ReasonForbidden"/>.
        /// </summary>
        /// <param name="denied">The exception.</param>
        /// <returns>The reason label.</returns>
        public static string ReasonFor(AccessDeniedException denied)
        {
            if (denied == null) return MuxAuthTelemetry.ReasonForbidden;
            if (String.Equals(denied.Reason, MuxAuthTelemetry.ReasonRemoteToolApprovalDisabled, StringComparison.Ordinal)) return MuxAuthTelemetry.ReasonRemoteToolApprovalDisabled;
            if (String.Equals(denied.ErrorCode, ErrorCodes.OriginNotAllowed, StringComparison.Ordinal)) return MuxAuthTelemetry.ReasonOriginNotAllowed;
            return MuxAuthTelemetry.ReasonForbidden;
        }

        /// <summary>
        /// The scheme label for an authentication scheme.
        /// </summary>
        /// <param name="scheme">The scheme.</param>
        /// <returns>bearer, ticket, session, or none.</returns>
        public static string SchemeLabel(AuthSchemeEnum scheme)
        {
            switch (scheme)
            {
                case AuthSchemeEnum.Bearer: return MuxAuthTelemetry.SchemeBearer;
                case AuthSchemeEnum.Ticket: return MuxAuthTelemetry.SchemeTicket;
                case AuthSchemeEnum.Session: return MuxAuthTelemetry.SchemeSession;
                default: return MuxAuthTelemetry.SchemeNone;
            }
        }

        #endregion

        #region Private-Methods

        // The scheme a refused request tried, in the hook's own order: an Authorization header, a WebSocket ticket, the
        // session cookie.
        private static string PresentedScheme(HttpContextBase ctx, int port)
        {
            if (!String.IsNullOrEmpty(ctx.Request.Headers["Authorization"])) return MuxAuthTelemetry.SchemeBearer;
            string? upgrade = ctx.Request.Headers["Upgrade"];
            bool webSocket = !String.IsNullOrEmpty(upgrade) && upgrade.Trim().Equals("websocket", StringComparison.OrdinalIgnoreCase);
            if (webSocket && !String.IsNullOrEmpty(ctx.Request.Query?.Elements?["ticket"])) return MuxAuthTelemetry.SchemeTicket;
            if (SessionCookie.Read(ctx.Request.Headers["Cookie"], port) != null) return MuxAuthTelemetry.SchemeSession;
            return MuxAuthTelemetry.SchemeNone;
        }

        #endregion
    }
}
