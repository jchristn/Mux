namespace Mux.Core.Observability
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Diagnostics.Metrics;

    /// <summary>
    /// Authentication and authorization metrics for the local server (audit row AUTH-12): one
    /// <see cref="MuxTelemetryNames.AuthRequests"/> count per request from Watson's <c>AuthenticateRequest</c> hook, by
    /// scheme and result, and one <see cref="MuxTelemetryNames.AuthzDenials"/> count per refusal, by reason. Every label
    /// value comes from a fixed set; anything else is counted as <c>other</c>.
    /// <para>Best-effort and thread safe: every member swallows its own failures and may be called concurrently.</para>
    /// </summary>
    public static class MuxAuthTelemetry
    {
        #region Public-Members

        /// <summary>Scheme: an <c>Authorization: Bearer</c> API key.</summary>
        public const string SchemeBearer = "bearer";

        /// <summary>Scheme: a single-use WebSocket ticket.</summary>
        public const string SchemeTicket = "ticket";

        /// <summary>Scheme: the dashboard session cookie.</summary>
        public const string SchemeSession = "session";

        /// <summary>Scheme: no credential was presented.</summary>
        public const string SchemeNone = "none";

        /// <summary>Result: the credential was valid.</summary>
        public const string ResultSuccess = "success";

        /// <summary>Result: a credential was presented and refused (including a rate-limited source).</summary>
        public const string ResultFailure = "failure";

        /// <summary>Result: no credential was presented.</summary>
        public const string ResultAnonymous = "anonymous";

        /// <summary>Denial reason: a PostAuthentication route without a valid credential (401).</summary>
        public const string ReasonUnauthenticated = "unauthenticated";

        /// <summary>Denial reason: too many failed attempts from the source (429).</summary>
        public const string ReasonRateLimited = "rate_limited";

        /// <summary>Denial reason: a browser origin that is not this server's and not listed (403).</summary>
        public const string ReasonOriginNotAllowed = "origin_not_allowed";

        /// <summary>Denial reason: a relayed tool approval while <c>cloud.allowRemoteToolApproval</c> is off (403).</summary>
        public const string ReasonRemoteToolApprovalDisabled = "remote_tool_approval_disabled";

        /// <summary>Denial reason: a route that accepts only a direct loopback caller (403).</summary>
        public const string ReasonLoopbackOnly = "loopback_only";

        /// <summary>Denial reason: any other refusal (403).</summary>
        public const string ReasonForbidden = "forbidden";

        #endregion

        #region Private-Members

        private static readonly HashSet<string> _Schemes = new HashSet<string>(StringComparer.Ordinal) { SchemeBearer, SchemeTicket, SchemeSession, SchemeNone };
        private static readonly HashSet<string> _Results = new HashSet<string>(StringComparer.Ordinal) { ResultSuccess, ResultFailure, ResultAnonymous };
        private static readonly HashSet<string> _Reasons = new HashSet<string>(StringComparer.Ordinal)
        {
            ReasonUnauthenticated, ReasonRateLimited, ReasonOriginNotAllowed, ReasonRemoteToolApprovalDisabled, ReasonLoopbackOnly, ReasonForbidden
        };

        private static readonly Counter<long> _Requests = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.AuthRequests, "{request}", "Local server requests by authentication scheme and result.");
        private static readonly Counter<long> _Denials = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.AuthzDenials, "{denial}", "Refused local server requests by denial reason.");

        #endregion

        #region Public-Methods

        /// <summary>
        /// Records one authentication decision. Never throws.
        /// </summary>
        /// <param name="scheme"><see cref="SchemeBearer"/>, <see cref="SchemeTicket"/>, <see cref="SchemeSession"/>, or <see cref="SchemeNone"/>.</param>
        /// <param name="result"><see cref="ResultSuccess"/>, <see cref="ResultFailure"/>, or <see cref="ResultAnonymous"/>.</param>
        public static void RecordRequest(string scheme, string result)
        {
            try
            {
                TagList tags = new TagList
                {
                    { MuxTelemetryNames.LabelScheme, Bounded(scheme, _Schemes) },
                    { MuxTelemetryNames.LabelResult, Bounded(result, _Results) }
                };
                _Requests.Add(1, tags);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Records one refused request. Never throws.
        /// </summary>
        /// <param name="reason">One of the <c>Reason</c> constants; anything else counts as <c>other</c>.</param>
        public static void RecordDenial(string? reason)
        {
            try
            {
                _Denials.Add(1, new KeyValuePair<string, object?>(MuxTelemetryNames.LabelReason, Bounded(reason, _Reasons)));
            }
            catch (Exception)
            {
            }
        }

        #endregion

        #region Private-Methods

        private static string Bounded(string? value, HashSet<string> allowed)
        {
            return value != null && allowed.Contains(value) ? value : "other";
        }

        #endregion
    }
}
