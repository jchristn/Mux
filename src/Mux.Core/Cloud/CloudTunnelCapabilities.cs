namespace Mux.Core.Cloud
{
    using System;
    using System.Collections.Generic;
    using MuxCloud.Protocol;

    /// <summary>
    /// The tunnel capabilities this mux advertises in <c>tunnel.hello</c>. The list is explicit: it names only what
    /// <see cref="CloudTunnelClient"/> implements, so a newer <c>MuxCloud.Protocol</c> package that defines more names in
    /// <see cref="TunnelCapabilities.All"/> never makes mux claim a feature it cannot serve. Opt-in capabilities carry the
    /// user's opt-in state and are advertised only while the feature is turned on (decision D15).
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class CloudTunnelCapabilities
    {
        #region Public-Members

        /// <summary>
        /// The relay capabilities this mux implements, in canonical order: relayed HTTP, streamed bodies, cancellation,
        /// WebSocket channels, and machine status pushes.
        /// </summary>
        public static readonly IReadOnlyList<string> Implemented = new List<string>
        {
            TunnelCapabilities.HttpRelay,
            TunnelCapabilities.HttpStreaming,
            TunnelCapabilities.HttpCancel,
            TunnelCapabilities.WsRelay,
            TunnelCapabilities.MachineStatus
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Build the advertised list: <see cref="Implemented"/>, then each opt-in capability that is turned on.
        /// </summary>
        /// <param name="endpointSyncEnabled">Whether endpoint sync is turned on; adds <see cref="TunnelCapabilities.EndpointSync"/>.</param>
        /// <returns>A new list; the caller may change it.</returns>
        public static List<string> Build(bool endpointSyncEnabled)
        {
            List<string> result = new List<string>(Implemented);
            if (endpointSyncEnabled) result.Add(TunnelCapabilities.EndpointSync);
            return result;
        }

        /// <summary>
        /// Whether a negotiated capability list contains a name.
        /// </summary>
        /// <param name="negotiated">The welcome's capabilities; null means none.</param>
        /// <param name="capability">Capability name (ordinal comparison); null or empty returns false.</param>
        /// <returns>True when present.</returns>
        public static bool Contains(IReadOnlyList<string>? negotiated, string? capability)
        {
            if (negotiated == null || string.IsNullOrEmpty(capability)) return false;
            foreach (string name in negotiated)
            {
                if (string.Equals(name, capability, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        #endregion
    }
}
