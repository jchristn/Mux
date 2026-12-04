namespace Mux.Core.Cloud
{
    using System;
    using System.Diagnostics;
    using System.Threading;
    using Mux.Core.Observability;

    /// <summary>
    /// The telemetry of one tunnel connection attempt: the <c>cloud tunnel connect</c> span and handshake timing up to
    /// the welcome, then the connection's lifetime until it ends. Created by <see cref="CloudTunnelClient"/> per dial.
    /// <para>Thread safety: <see cref="Welcomed"/> and <see cref="Finish"/> may race once; each records at most once.</para>
    /// </summary>
    internal sealed class CloudTunnelAttempt
    {
        #region Private-Members

        private readonly long _Started = Stopwatch.GetTimestamp();
        private readonly Activity? _Span;
        private long _WelcomedAt;
        private int _Finished;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Start an attempt and its span.
        /// </summary>
        /// <param name="serverUrl">The Mux Cloud URL; only its host goes on the span.</param>
        internal CloudTunnelAttempt(string? serverUrl)
        {
            string? host = null;
            if (!string.IsNullOrWhiteSpace(serverUrl) && Uri.TryCreate(serverUrl, UriKind.Absolute, out Uri? uri)) host = uri.Host;
            _Span = MuxCloudTelemetry.StartConnectSpan(host);
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// The cloud welcomed the machine: record a connected handshake and close the span.
        /// </summary>
        internal void Welcomed()
        {
            if (Interlocked.CompareExchange(ref _WelcomedAt, Stopwatch.GetTimestamp(), 0) != 0) return;
            MuxCloudTelemetry.RecordConnect(MuxCloudTelemetry.OutcomeConnected, null, MuxTelemetry.SecondsSince(_Started));
            MuxTelemetry.SetOk(_Span);
            MuxTelemetry.Stop(_Span);
        }

        /// <summary>
        /// The attempt ended: a failed or cancelled handshake, or the end of an established tunnel.
        /// </summary>
        /// <param name="outcome">The connection outcome.</param>
        /// <param name="stopped">True when the client was stopped (not a failure).</param>
        internal void Finish(CloudConnectionOutcome outcome, bool stopped)
        {
            if (Interlocked.Exchange(ref _Finished, 1) != 0) return;
            string reason = stopped ? CloudReasonCodes.TurnedOff : outcome?.ReasonCode ?? string.Empty;
            long welcomedAt = Interlocked.Read(ref _WelcomedAt);
            if (welcomedAt != 0)
            {
                MuxCloudTelemetry.RecordDisconnect(reason, MuxTelemetry.SecondsSince(welcomedAt));
                return;
            }

            MuxCloudTelemetry.RecordConnect(stopped ? MuxTelemetryNames.OutcomeCancelled : MuxTelemetryNames.OutcomeFailed, stopped ? null : reason, MuxTelemetry.SecondsSince(_Started));
            MuxTelemetry.SetTag(_Span, MuxTelemetryNames.AttrCloudReason, MuxCloudTelemetry.ReasonLabel(reason));
            if (stopped) MuxTelemetry.SetOk(_Span);
            else MuxTelemetry.SetError(_Span, MuxCloudTelemetry.ReasonLabel(reason), outcome?.Reason);
            MuxTelemetry.Stop(_Span);
        }

        #endregion
    }
}
