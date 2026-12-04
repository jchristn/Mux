namespace Mux.Server.Security
{
    using System;
    using System.Diagnostics;
    using Mux.Server.Http;

    /// <summary>
    /// The typed per-request context the local server attaches to <c>HttpContextBase.Metadata</c>. Pre-routing sets the
    /// identifiers and source; Watson's <c>AuthenticateRequest</c> hook sets the principal; the route wrapper sets the
    /// route template and operation. Handlers, the WebSocket bridge, logs, and error bodies read it.
    /// <para>Thread safety: written by the request's own pipeline steps in order, then read by its handler.</para>
    /// </summary>
    public sealed class RequestContext
    {
        #region Public-Members

        /// <summary>
        /// The request id echoed in the <c>X-Request-Id</c> response header, error bodies, and logs. Never null.
        /// </summary>
        public string RequestId
        {
            get { return _RequestId; }
            set { _RequestId = value ?? String.Empty; }
        }

        /// <summary>
        /// The correlation id: the inbound <c>X-Correlation-Id</c> when well formed, else the request id. Never null.
        /// </summary>
        public string CorrelationId
        {
            get { return _CorrelationId; }
            set { _CorrelationId = value ?? String.Empty; }
        }

        /// <summary>
        /// The W3C trace id of Watson's request span, or empty when tracing is off.
        /// </summary>
        public string TraceId
        {
            get { return Activity?.TraceId.ToString() ?? String.Empty; }
        }

        /// <summary>
        /// Watson's request span, kept so the request log line written after the span stops still carries its trace id.
        /// Null when tracing is off.
        /// </summary>
        public Activity? Activity { get; set; }

        /// <summary>
        /// UTC time the request entered pre-routing.
        /// </summary>
        public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// The TCP peer address, or empty.
        /// </summary>
        public string SourceAddress
        {
            get { return _SourceAddress; }
            set { _SourceAddress = value ?? String.Empty; }
        }

        /// <summary>
        /// Whether the request arrived through the Mux Cloud relay (<see cref="RelayContext.IsRelayed"/>).
        /// </summary>
        public bool IsRelayed { get; set; }

        /// <summary>
        /// The sanitized relay base path, for example <c>/m/mch_abc</c>, or empty for a direct call.
        /// </summary>
        public string RelayBasePath
        {
            get { return _RelayBasePath; }
            set { _RelayBasePath = value ?? String.Empty; }
        }

        /// <summary>
        /// Whether the request presented a valid credential.
        /// </summary>
        public bool Authenticated { get; set; }

        /// <summary>
        /// The scheme that authenticated the request, or <see cref="AuthSchemeEnum.None"/>.
        /// </summary>
        public AuthSchemeEnum Scheme { get; set; } = AuthSchemeEnum.None;

        /// <summary>
        /// The authenticated principal, or <see cref="PrincipalKindEnum.None"/>.
        /// </summary>
        public PrincipalKindEnum Principal { get; set; } = PrincipalKindEnum.None;

        /// <summary>
        /// Whether the <c>AuthenticateRequest</c> hook has run for this request.
        /// </summary>
        public bool AuthenticationResolved { get; set; }

        /// <summary>
        /// The matched route template, for example <c>/v3.0/api/endpoints/{id}</c>, or empty before routing.
        /// </summary>
        public string PathTemplate
        {
            get { return _PathTemplate; }
            set { _PathTemplate = value ?? String.Empty; }
        }

        /// <summary>
        /// The matched route's operation class, or null before routing and for unrouted requests.
        /// </summary>
        public RouteOperationEnum? Operation { get; set; }

        /// <summary>
        /// The reason a step refusing this request named for the <c>mux.authz.denials</c> metric (a
        /// <see cref="Mux.Core.Observability.MuxAuthTelemetry"/> <c>Reason</c> value), or null to use the status.
        /// </summary>
        public string? DenialReason { get; set; }

        #endregion

        #region Private-Members

        private string _RequestId = String.Empty;
        private string _CorrelationId = String.Empty;
        private string _SourceAddress = String.Empty;
        private string _RelayBasePath = String.Empty;
        private string _PathTemplate = String.Empty;

        #endregion
    }
}
