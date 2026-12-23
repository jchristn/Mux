namespace Mux.Core.Runs
{
    using System;
    using System.Text.Json;
    using System.Text.Json.Nodes;

    /// <summary>
    /// A saved conversation was cut back by a rewind (<c>/retry</c>, <c>/undo --conversation</c>, or
    /// <c>POST /v3.0/api/sessions/{id}/retry</c>). Travels as the <c>session_rewound</c> WebSocket frame so every surface
    /// viewing the session replaces its transcript instead of keeping the cut turn. The frame is
    /// <c>{ "eventType": "session_rewound", "sessionId", "messageCount", "removedCount", "filesRestored" }</c>.
    /// </summary>
    public sealed class SessionRewoundNotice
    {
        #region Public-Members

        /// <summary>The frame's <c>eventType</c>.</summary>
        public const string EventType = "session_rewound";

        private string _SessionId = string.Empty;
        private int _MessageCount;
        private int _RemovedCount;

        /// <summary>The session that was rewound. Never null; null becomes empty.</summary>
        public string SessionId
        {
            get => _SessionId;
            set => _SessionId = value ?? string.Empty;
        }

        /// <summary>How many messages the conversation holds after the rewind. Never negative.</summary>
        public int MessageCount
        {
            get => _MessageCount;
            set => _MessageCount = Math.Max(0, value);
        }

        /// <summary>How many messages the rewind cut. Never negative.</summary>
        public int RemovedCount
        {
            get => _RemovedCount;
            set => _RemovedCount = Math.Max(0, value);
        }

        /// <summary>Whether the files were restored to the state before the cut turn.</summary>
        public bool FilesRestored { get; set; }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The <c>session_rewound</c> frame as JSON text.
        /// </summary>
        /// <returns>The frame.</returns>
        public string ToFrameJson()
        {
            JsonObject frame = new JsonObject
            {
                ["eventType"] = EventType,
                ["sessionId"] = SessionId,
                ["messageCount"] = MessageCount,
                ["removedCount"] = RemovedCount,
                ["filesRestored"] = FilesRestored
            };
            return frame.ToJsonString();
        }

        /// <summary>
        /// Reads a <c>session_rewound</c> frame. Missing or mistyped fields take their defaults.
        /// </summary>
        /// <param name="frame">The parsed frame.</param>
        /// <returns>The notice, or null when the element is not a <c>session_rewound</c> object.</returns>
        public static SessionRewoundNotice? FromFrame(JsonElement frame)
        {
            if (frame.ValueKind != JsonValueKind.Object) return null;
            if (!frame.TryGetProperty("eventType", out JsonElement type) || type.ValueKind != JsonValueKind.String || type.GetString() != EventType) return null;
            return new SessionRewoundNotice
            {
                SessionId = ReadString(frame, "sessionId"),
                MessageCount = ReadInt(frame, "messageCount"),
                RemovedCount = ReadInt(frame, "removedCount"),
                FilesRestored = frame.TryGetProperty("filesRestored", out JsonElement files) && files.ValueKind == JsonValueKind.True
            };
        }

        #endregion

        #region Private-Methods

        private static string ReadString(JsonElement frame, string name)
        {
            return frame.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
        }

        private static int ReadInt(JsonElement frame, string name)
        {
            return frame.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : 0;
        }

        #endregion
    }
}
