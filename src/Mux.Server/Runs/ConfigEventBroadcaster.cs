namespace Mux.Server.Runs
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Endpoints;
    using Mux.Core.Settings;

    /// <summary>
    /// Fans configuration change events out to the WebSocket clients subscribed with <c>all: true</c>: an
    /// <c>endpoints_changed</c> frame when the endpoint list on disk changed and a <c>config_changed</c> frame per other
    /// configuration file (see <see cref="ConfigEventFrames"/>). The server feeds it from a
    /// <see cref="ConfigChangeSubscription"/>, so every change reaches every client whoever made it.
    /// <para>Thread safety: safe for concurrent use. Listeners run on the publishing thread and must not throw or
    /// block.</para>
    /// </summary>
    public sealed class ConfigEventBroadcaster
    {
        #region Private-Members

        private readonly object _Sync = new object();
        private readonly List<Action<string>> _Listeners = new List<Action<string>>();
        private ConfigRecordTracker? _Records;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register a listener that receives each frame as JSON text. The first listener also takes the snapshot of
        /// configuration records that <c>config_changed</c> record ids are computed against.
        /// </summary>
        /// <param name="listener">The callback. Ignored when null.</param>
        public void AddListener(Action<string> listener)
        {
            if (listener == null) return;
            lock (_Sync)
            {
                _Listeners.Add(listener);
                if (_Records == null)
                {
                    try { _Records = new ConfigRecordTracker(SettingsLoader.GetConfigDirectory()); }
                    catch (Exception) { /* record ids are best-effort */ }
                }
            }
        }

        /// <summary>
        /// Remove a listener added with <see cref="AddListener"/>.
        /// </summary>
        /// <param name="listener">The callback. Ignored when null or not registered.</param>
        public void RemoveListener(Action<string> listener)
        {
            if (listener == null) return;
            lock (_Sync) { _Listeners.Remove(listener); }
        }

        /// <summary>
        /// Send an <c>endpoints_changed</c> frame to every listener.
        /// </summary>
        /// <param name="change">The change. Ignored when null.</param>
        public void PublishEndpointsChanged(EndpointsChangedEventArgs change)
        {
            if (change == null) return;
            Publish(ConfigEventFrames.EndpointsChanged(change));
        }

        /// <summary>
        /// Send a <c>config_changed</c> frame to every listener.
        /// </summary>
        /// <param name="change">The change. Ignored when null.</param>
        public void PublishConfigChanged(ConfigChangedEventArgs change)
        {
            if (change == null) return;
            ConfigRecordTracker? records;
            lock (_Sync) { records = _Records; }
            Publish(ConfigEventFrames.ConfigChanged(change, records?.Diff(change.FileName)));
        }

        /// <summary>
        /// Send a <c>pricing_refreshed</c> frame to every listener.
        /// </summary>
        /// <param name="result">The refresh outcome. Ignored when null.</param>
        public void PublishPricingRefreshed(Mux.Core.Pricing.PricingRefreshResult result)
        {
            if (result == null) return;
            Publish(ConfigEventFrames.PricingRefreshed(result));
        }

        #endregion

        #region Private-Methods

        private void Publish(string frame)
        {
            List<Action<string>> listeners;
            lock (_Sync) { listeners = new List<Action<string>>(_Listeners); }
            foreach (Action<string> listener in listeners)
            {
                try { listener(frame); }
                catch (Exception) { /* a listener must never break the broadcaster */ }
            }
        }

        #endregion
    }
}
