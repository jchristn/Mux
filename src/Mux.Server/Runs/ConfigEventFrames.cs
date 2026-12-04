namespace Mux.Server.Runs
{
    using System;
    using System.Text.Json.Nodes;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Settings;

    /// <summary>
    /// The WebSocket frames for configuration changes (documented in <c>WEBSOCKETS_API.md</c>). They carry ids, names,
    /// and change kinds only, never configuration values or secrets.
    /// </summary>
    public static class ConfigEventFrames
    {
        #region Public-Members

        /// <summary>The <c>eventType</c> of the endpoint list frame.</summary>
        public const string EndpointsChangedEvent = "endpoints_changed";

        /// <summary>The <c>eventType</c> of the other configuration files frame.</summary>
        public const string ConfigChangedEvent = "config_changed";

        #endregion

        #region Public-Methods

        /// <summary>
        /// The <c>endpoints_changed</c> frame: <c>{ eventType, change, origin, endpointIds }</c>.
        /// </summary>
        /// <param name="change">The change.</param>
        /// <returns>The frame as JSON text.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        public static string EndpointsChanged(EndpointsChangedEventArgs change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            JsonArray ids = new JsonArray();
            foreach (string id in change.EndpointIds) ids.Add(id);
            JsonObject frame = new JsonObject
            {
                ["eventType"] = EndpointsChangedEvent,
                ["change"] = ChangeName(change.Change),
                ["origin"] = OriginName(change.Origin),
                ["endpointIds"] = ids
            };
            return frame.ToJsonString();
        }

        /// <summary>
        /// The <c>config_changed</c> frame: <c>{ eventType, change, section, file }</c>.
        /// </summary>
        /// <param name="change">The change.</param>
        /// <returns>The frame as JSON text.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        public static string ConfigChanged(ConfigChangedEventArgs change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            JsonObject frame = new JsonObject
            {
                ["eventType"] = ConfigChangedEvent,
                ["change"] = ChangeName(change.Change),
                ["section"] = change.Section ?? string.Empty,
                ["file"] = change.FileName ?? string.Empty
            };
            return frame.ToJsonString();
        }

        #endregion

        #region Private-Methods

        private static string ChangeName(ConfigFileChangeKindEnum change)
        {
            switch (change)
            {
                case ConfigFileChangeKindEnum.Removed: return "removed";
                case ConfigFileChangeKindEnum.Invalid: return "invalid";
                default: return "changed";
            }
        }

        private static string OriginName(EndpointChangeOriginEnum origin)
        {
            switch (origin)
            {
                case EndpointChangeOriginEnum.Local: return "local";
                case EndpointChangeOriginEnum.Rest: return "rest";
                case EndpointChangeOriginEnum.Relay: return "relay";
                case EndpointChangeOriginEnum.Sync: return "sync";
                default: return "file";
            }
        }

        #endregion
    }
}
