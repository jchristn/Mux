namespace Mux.Core.Observability
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Diagnostics.Metrics;
    using Mux.Core.Cloud;

    /// <summary>
    /// Telemetry for the Mux Cloud tunnel and relay (TEL-2): tunnel state, connection attempts and their handshake time,
    /// disconnects and connection lifetime, relayed requests and WebSocket channels, and the spans where a relayed
    /// request crosses from the tunnel into the local API. Emitted on the shared <c>Mux</c> meter and activity source.
    /// Labels are bounded: reasons are <see cref="CloudReasonCodes"/> values, never close descriptions, machine ids,
    /// or URLs (those go on spans).
    /// <para>Best-effort and thread safe: every member swallows its own failures and may be called concurrently.</para>
    /// </summary>
    public static class MuxCloudTelemetry
    {
        #region Public-Members

        /// <summary>Connect outcome: the cloud welcomed the machine.</summary>
        public const string OutcomeConnected = "connected";

        /// <summary>Relay outcome: the machine refused the stream (stream cap reached).</summary>
        public const string OutcomeRejected = "rejected";

        /// <summary>Relay kind: a relayed HTTP request.</summary>
        public const string KindHttp = "http";

        /// <summary>Relay kind: a relayed WebSocket channel.</summary>
        public const string KindWebSocket = "websocket";

        /// <summary>Reason value used when no reason applies.</summary>
        public const string ReasonNone = "none";

        /// <summary>
        /// The state label values of <see cref="MuxTelemetryNames.CloudTunnelState"/>, one per <see cref="CloudStateEnum"/>.
        /// </summary>
        public static IReadOnlyList<string> StateLabels
        {
            get => _StateLabels;
        }

        #endregion

        #region Private-Members

        private static readonly string[] _StateLabels = new string[] { "disabled", "connecting", "connected", "reconnecting", "signed_out", "revoked" };

        private static readonly HashSet<string> _Reasons = new HashSet<string>(StringComparer.Ordinal)
        {
            CloudReasonCodes.NotSignedIn, CloudReasonCodes.TurnedOff, CloudReasonCodes.AgentNotRunning, CloudReasonCodes.AnotherProcess,
            CloudReasonCodes.NotHostedHere, CloudReasonCodes.ClockSkew, CloudReasonCodes.CredentialRejected, CloudReasonCodes.Removed,
            CloudReasonCodes.UpgradeRequired, CloudReasonCodes.Unreachable, CloudReasonCodes.ConnectionDropped, CloudReasonCodes.HeartbeatTimeout,
            CloudReasonCodes.Replaced, CloudReasonCodes.ServerRestarting, CloudReasonCodes.RateLimited, CloudReasonCodes.HandshakeRejected
        };

        private static readonly Counter<long> _Connects = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.CloudTunnelConnects, "{attempt}", "Mux Cloud tunnel connection attempts by outcome and reason.");
        private static readonly Histogram<double> _HandshakeDuration = MuxTelemetry.Meter.CreateHistogram<double>(MuxTelemetryNames.CloudTunnelHandshakeDuration, "s", "Time from dialing Mux Cloud to the welcome or refusal.");
        private static readonly Counter<long> _Disconnects = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.CloudTunnelDisconnects, "{disconnect}", "Established Mux Cloud tunnels that ended, by reason.");
        private static readonly Histogram<double> _ConnectionDuration = MuxTelemetry.Meter.CreateHistogram<double>(MuxTelemetryNames.CloudTunnelConnectionDuration, "s", "How long established Mux Cloud tunnels stayed up, by reason.");
        private static readonly Counter<long> _RelayRequests = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.CloudRelayRequests, "{request}", "Relayed requests and WebSocket channels by kind and outcome.");
        private static readonly Histogram<double> _RelayDuration = MuxTelemetry.Meter.CreateHistogram<double>(MuxTelemetryNames.CloudRelayDuration, "s", "Relayed request and WebSocket channel duration.");
        private static readonly UpDownCounter<long> _WsChannelsActive = MuxTelemetry.Meter.CreateUpDownCounter<long>(MuxTelemetryNames.CloudWsChannelsActive, "{channel}", "Relayed WebSocket channels open now.");
        private static readonly ConcurrentDictionary<object, Func<CloudStateEnum>> _Tunnels = new ConcurrentDictionary<object, Func<CloudStateEnum>>(ReferenceEqualityComparer.Instance);

        #endregion

        #region Constructors-and-Factories

        static MuxCloudTelemetry()
        {
            try
            {
                MuxTelemetry.Meter.CreateObservableGauge<long>(MuxTelemetryNames.CloudTunnelState, ObserveStates, "{tunnel}", "Running Mux Cloud tunnel clients in each connection state.");
            }
            catch (Exception)
            {
                // Best-effort: telemetry setup must never prevent mux from loading.
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The bounded state label for a tunnel state.
        /// </summary>
        /// <param name="state">The state.</param>
        /// <returns>One of <see cref="StateLabels"/>.</returns>
        public static string StateLabel(CloudStateEnum state)
        {
            int index = (int)state;
            return index >= 0 && index < _StateLabels.Length ? _StateLabels[index] : _StateLabels[0];
        }

        /// <summary>
        /// The bounded reason label for a reason code: a <see cref="CloudReasonCodes"/> value, <see cref="ReasonNone"/> for
        /// a blank code, or <c>other</c>.
        /// </summary>
        /// <param name="reasonCode">The reason code, or null.</param>
        /// <returns>The label. Never null.</returns>
        public static string ReasonLabel(string? reasonCode)
        {
            if (string.IsNullOrWhiteSpace(reasonCode)) return ReasonNone;
            return _Reasons.Contains(reasonCode) ? reasonCode : "other";
        }

        /// <summary>
        /// Registers a running tunnel client with the state gauge. Never throws.
        /// </summary>
        /// <param name="owner">The client.</param>
        /// <param name="readState">Reads the client's current state.</param>
        public static void RegisterTunnel(object owner, Func<CloudStateEnum> readState)
        {
            if (owner == null || readState == null) return;
            try { _Tunnels[owner] = readState; } catch (Exception) { }
        }

        /// <summary>
        /// Removes a tunnel client from the state gauge. Never throws.
        /// </summary>
        /// <param name="owner">The client passed to <see cref="RegisterTunnel"/>.</param>
        public static void UnregisterTunnel(object owner)
        {
            if (owner == null) return;
            try { _Tunnels.TryRemove(owner, out _); } catch (Exception) { }
        }

        /// <summary>
        /// Starts the <c>cloud tunnel connect</c> client span for one connection attempt. The span is a new root and is
        /// never made current, so nothing started later on the tunnel's loop attaches to it. Never throws.
        /// </summary>
        /// <param name="serverAddress">The Mux Cloud host (span only).</param>
        /// <returns>The span, or null when nothing is listening.</returns>
        public static Activity? StartConnectSpan(string? serverAddress)
        {
            Activity? previous = Activity.Current;
            Activity? span = MuxTelemetry.StartActivity("cloud tunnel connect", ActivityKind.Client, default(ActivityContext));
            MuxTelemetry.SetTag(span, MuxTelemetryNames.AttrServerAddress, serverAddress);
            try { Activity.Current = previous; } catch (Exception) { }
            return span;
        }

        /// <summary>
        /// Records the end of a tunnel handshake. Never throws.
        /// </summary>
        /// <param name="outcome"><see cref="OutcomeConnected"/>, <see cref="MuxTelemetryNames.OutcomeFailed"/>, or <see cref="MuxTelemetryNames.OutcomeCancelled"/>.</param>
        /// <param name="reasonCode">A <see cref="CloudReasonCodes"/> value for a failure, or null.</param>
        /// <param name="seconds">Seconds from dialing to the welcome or refusal.</param>
        public static void RecordConnect(string outcome, string? reasonCode, double seconds)
        {
            try
            {
                TagList tags = new TagList
                {
                    { MuxTelemetryNames.LabelOutcome, MuxTelemetry.SanitizeCode(outcome) },
                    { MuxTelemetryNames.LabelReason, ReasonLabel(reasonCode) }
                };
                _Connects.Add(1, tags);
                _HandshakeDuration.Record(seconds, new KeyValuePair<string, object?>(MuxTelemetryNames.LabelOutcome, MuxTelemetry.SanitizeCode(outcome)));
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Records the end of an established tunnel. Never throws.
        /// </summary>
        /// <param name="reasonCode">The <see cref="CloudReasonCodes"/> value that ended it.</param>
        /// <param name="seconds">How long the tunnel was up.</param>
        public static void RecordDisconnect(string? reasonCode, double seconds)
        {
            try
            {
                KeyValuePair<string, object?> tag = new KeyValuePair<string, object?>(MuxTelemetryNames.LabelReason, ReasonLabel(reasonCode));
                _Disconnects.Add(1, tag);
                _ConnectionDuration.Record(seconds, tag);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Starts the server span for a relayed request or WebSocket open (<c>cloud relay http</c> or
        /// <c>cloud relay websocket</c>). The span continues the caller's trace when the relayed request carries a valid
        /// W3C <c>traceparent</c>, and otherwise starts a new trace rather than inheriting the tunnel loop's context.
        /// Never throws.
        /// </summary>
        /// <param name="kind"><see cref="KindHttp"/> or <see cref="KindWebSocket"/>.</param>
        /// <param name="method">The relayed method (span only), or null.</param>
        /// <param name="traceParent">The relayed <c>traceparent</c> header, or null.</param>
        /// <param name="traceState">The relayed <c>tracestate</c> header, or null.</param>
        /// <returns>The span, or null when nothing is listening.</returns>
        public static Activity? StartRelaySpan(string kind, string? method, string? traceParent, string? traceState)
        {
            ActivityContext parent = default(ActivityContext);
            try
            {
                if (!string.IsNullOrWhiteSpace(traceParent) && ActivityContext.TryParse(traceParent.Trim(), traceState, out ActivityContext parsed))
                {
                    parent = parsed;
                }
            }
            catch (Exception)
            {
            }

            Activity? span = MuxTelemetry.StartActivity(kind == KindWebSocket ? "cloud relay websocket" : "cloud relay http", ActivityKind.Server, parent);
            MuxTelemetry.SetTag(span, MuxTelemetryNames.AttrHttpMethod, method);
            return span;
        }

        /// <summary>
        /// Records a finished relayed request or WebSocket channel. Never throws.
        /// </summary>
        /// <param name="kind"><see cref="KindHttp"/> or <see cref="KindWebSocket"/>.</param>
        /// <param name="outcome"><see cref="MuxTelemetryNames.OutcomeSuccess"/>, <see cref="OutcomeRejected"/>, <see cref="MuxTelemetryNames.OutcomeCancelled"/>, or <see cref="MuxTelemetryNames.OutcomeError"/>.</param>
        /// <param name="seconds">Duration in seconds (a channel's whole lifetime).</param>
        public static void RecordRelay(string kind, string outcome, double seconds)
        {
            try
            {
                TagList tags = new TagList
                {
                    { MuxTelemetryNames.LabelKind, kind == KindWebSocket ? KindWebSocket : KindHttp },
                    { MuxTelemetryNames.LabelOutcome, MuxTelemetry.SanitizeCode(outcome) }
                };
                _RelayRequests.Add(1, tags);
                _RelayDuration.Record(seconds, tags);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Moves the open WebSocket channel gauge. Never throws.
        /// </summary>
        /// <param name="delta">+1 when a channel opens, -1 when it closes.</param>
        public static void AddWsChannel(int delta)
        {
            try
            {
                _WsChannelsActive.Add(delta);
            }
            catch (Exception)
            {
            }
        }

        #endregion

        #region Private-Methods

        private static IEnumerable<Measurement<long>> ObserveStates()
        {
            long[] counts = new long[_StateLabels.Length];
            try
            {
                foreach (KeyValuePair<object, Func<CloudStateEnum>> tunnel in _Tunnels)
                {
                    int index = (int)tunnel.Value();
                    if (index >= 0 && index < counts.Length) counts[index]++;
                }
            }
            catch (Exception)
            {
            }

            List<Measurement<long>> result = new List<Measurement<long>>(_StateLabels.Length);
            for (int i = 0; i < _StateLabels.Length; i++)
            {
                result.Add(new Measurement<long>(counts[i], new KeyValuePair<string, object?>(MuxTelemetryNames.LabelState, _StateLabels[i])));
            }

            return result;
        }

        #endregion
    }
}
