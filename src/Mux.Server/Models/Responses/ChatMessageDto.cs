namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// A single chat message in a dashboard chat request or a persisted conversation. Carries optional tool
    /// calls (assistant) and a tool-call id (tool result) so tool-using transcripts authored on any surface
    /// round-trip through the web surface without losing structure.
    /// </summary>
    public class ChatMessageDto
    {
        /// <summary>Role: user, assistant, system, or tool.</summary>
        public string Role { get; set; } = "user";

        /// <summary>Message content.</summary>
        public string Content { get; set; } = string.Empty;

        /// <summary>The assistant's reasoning ("thinking") for this message, or null when none.</summary>
        public string? Reasoning { get; set; } = null;

        /// <summary>Opaque provider continuation state; retained for resumed tool conversations.</summary>
        public System.Text.Json.JsonElement? ProviderState { get; set; }

        /// <summary>Transcript-only notice, never included in model context.</summary>
        public bool DisplayOnly { get; set; }

        /// <summary>For a user message mux added inside a turn (a verify or stop-hook hand-back, steering), where it came
        /// from: <c>verify</c>, <c>stop_hook</c>, or <c>steering</c>. Null for a typed prompt and for other roles.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? Origin { get; set; }
        /// <summary>True for a user message sent into a running turn (steering) rather than as a new prompt; null (omitted) otherwise.</summary>
        public bool? Steering { get; set; }

        /// <summary>The model that produced this message, when known.</summary>
        public string? Model { get; set; }

        /// <summary>Persisted per-response timing and token metrics, when available.</summary>
        public ChatStats? Stats { get; set; }

        /// <summary>Tool calls requested by the assistant, or null when none.</summary>
        public List<ChatToolCallDto>? ToolCalls { get; set; } = null;

        /// <summary>The id of the tool call this message is a result for, or null when not a tool result.</summary>
        public string? ToolCallId { get; set; } = null;
    }
}
