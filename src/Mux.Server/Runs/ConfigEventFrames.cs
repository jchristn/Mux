namespace Mux.Server.Runs
{
    using System;
    using System.Collections.Generic;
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

        /// <summary>The <c>eventType</c> of the pricing refresh frame.</summary>
        public const string PricingRefreshedEvent = "pricing_refreshed";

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
            return ConfigChanged(change, null);
        }

        /// <summary>
        /// The <c>config_changed</c> frame: <c>{ eventType, change, section, file, recordIds? }</c>. <c>recordIds</c>
        /// is present for files whose records carry ids (see <see cref="ConfigRecordTracker"/>).
        /// </summary>
        /// <param name="change">The change.</param>
        /// <param name="recordIds">The ids of the records added, changed, or removed; null omits the field.</param>
        /// <returns>The frame as JSON text.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        public static string ConfigChanged(ConfigChangedEventArgs change, IReadOnlyList<string>? recordIds)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            JsonObject frame = new JsonObject
            {
                ["eventType"] = ConfigChangedEvent,
                ["change"] = ChangeName(change.Change),
                ["section"] = change.Section ?? string.Empty,
                ["file"] = change.FileName ?? string.Empty
            };
            if (recordIds != null)
            {
                JsonArray ids = new JsonArray();
                foreach (string id in recordIds) ids.Add(id);
                frame["recordIds"] = ids;
            }

            return frame.ToJsonString();
        }

        /// <summary>
        /// The <c>pricing_refreshed</c> frame: <c>{ eventType, source, success, modelCount, fetchedUtc, errorCode }</c>. It
        /// carries the outcome only, never prices; clients re-read <c>/v3.0/api/pricing/source</c> and the price list.
        /// </summary>
        /// <param name="result">The refresh outcome.</param>
        /// <returns>The frame as JSON text.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="result"/> is null.</exception>
        public static string PricingRefreshed(Mux.Core.Pricing.PricingRefreshResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            JsonObject frame = new JsonObject
            {
                ["eventType"] = PricingRefreshedEvent,
                ["source"] = result.Source,
                ["success"] = result.Success,
                ["modelCount"] = result.ModelCount,
                ["fetchedUtc"] = result.FetchedUtc?.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                ["errorCode"] = result.ErrorCode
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
