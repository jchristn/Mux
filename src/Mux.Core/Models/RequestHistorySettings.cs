namespace Mux.Core.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Request history for the local REST server (<c>rest.requestHistory</c> in <c>settings.json</c>): whether calls are
    /// recorded in <c>requests.db</c>, how long they are kept, and how much of each body is kept. Headers that carry
    /// credentials are always redacted, and the bodies of routes that carry secrets or conversation content are never
    /// stored. Every member applies live.
    /// </summary>
    public class RequestHistorySettings
    {
        #region Private-Members

        private bool _Enabled = true;
        private int _RetentionDays = 7;
        private int _MaxBodyBytes = 65536;
        private int _MaxEntries = 10000;

        #endregion

        #region Public-Members

        /// <summary>
        /// Whether requests are recorded. Defaults to true. When false, nothing is recorded and the list routes return
        /// empty pages.
        /// </summary>
        [JsonPropertyName("enabled")]
        public bool Enabled
        {
            get => _Enabled;
            set => _Enabled = value;
        }

        /// <summary>
        /// Days to keep recorded requests. Clamped to 1-3650. Defaults to 7.
        /// </summary>
        [JsonPropertyName("retentionDays")]
        public int RetentionDays
        {
            get => _RetentionDays;
            set => _RetentionDays = Math.Clamp(value, 1, 3650);
        }

        /// <summary>
        /// Most bytes of a request or response body kept; longer bodies are truncated and marked. Zero keeps no bodies.
        /// Clamped to 0-1048576. Defaults to 65536.
        /// </summary>
        [JsonPropertyName("maxBodyBytes")]
        public int MaxBodyBytes
        {
            get => _MaxBodyBytes;
            set => _MaxBodyBytes = Math.Clamp(value, 0, 1048576);
        }

        /// <summary>
        /// Most entries kept; the oldest are pruned beyond it. Clamped to 100-1000000. Defaults to 10000.
        /// </summary>
        [JsonPropertyName("maxEntries")]
        public int MaxEntries
        {
            get => _MaxEntries;
            set => _MaxEntries = Math.Clamp(value, 100, 1000000);
        }

        #endregion
    }
}
