namespace Mux.Server.Security
{
    using System.Diagnostics;

    /// <summary>
    /// Per-request state the local server attaches to <c>HttpContextBase.Metadata</c> before routing: the request id,
    /// Watson's request span, and the authentication outcome every route and the WebSocket bridge consult.
    /// <para>Thread safety: written once before routing, then read by the request's own handler.</para>
    /// </summary>
    public sealed class RequestState
    {
        #region Public-Members

        /// <summary>
        /// The request id echoed in the <c>X-Request-Id</c> response header, error bodies, and logs. Never null.
        /// </summary>
        public string RequestId { get; set; } = string.Empty;

        /// <summary>
        /// Watson's request span, kept so the request log line written after the span stops still carries its trace id.
        /// Null when tracing is off.
        /// </summary>
        public Activity? Activity { get; set; }

        /// <summary>
        /// Whether the request presented a valid credential.
        /// </summary>
        public bool Authenticated { get; set; }

        /// <summary>
        /// The scheme that authenticated the request, or <see cref="AuthSchemeEnum.None"/>.
        /// </summary>
        public AuthSchemeEnum Scheme { get; set; } = AuthSchemeEnum.None;

        #endregion
    }
}
