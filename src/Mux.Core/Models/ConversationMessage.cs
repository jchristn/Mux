namespace Mux.Core.Models
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Enums;

    /// <summary>
    /// Represents a single message in a conversation, including role, content, and optional tool calls.
    /// </summary>
    public class ConversationMessage
    {
        #region Private-Members

        private RoleEnum _Role = RoleEnum.User;
        private string? _Content = null;
        private string? _Reasoning = null;
        private List<ToolCall>? _ToolCalls = null;
        private string? _ToolCallId = null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ConversationMessage"/> class with default values.
        /// </summary>
        public ConversationMessage()
        {
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// The role of the message author.
        /// </summary>
        [JsonPropertyName("role")]
        public RoleEnum Role
        {
            get => _Role;
            set => _Role = value;
        }

        /// <summary>
        /// The text content of the message, or null if the message contains only tool calls.
        /// </summary>
        [JsonPropertyName("content")]
        public string? Content
        {
            get => _Content;
            set => _Content = value;
        }

        /// <summary>
        /// The assistant's reasoning ("thinking") text for this message, or null when the model produced none
        /// (or the message is not an assistant message). Persisted with the conversation so every surface can
        /// show a collapsible thinking section that survives reloads, but never sent back to the model
        /// (<see cref="Mux.Core.Llm.LlmClient"/> maps role, content, tool calls, and opaque provider continuation state into a request).
        /// </summary>
        [JsonPropertyName("reasoning")]
        public string? Reasoning
        {
            get => _Reasoning;
            set => _Reasoning = value;
        }

        /// <summary>
        /// The list of tool calls requested by the assistant, or null if none.
        /// </summary>
        [JsonPropertyName("toolCalls")]
        public List<ToolCall>? ToolCalls
        {
            get => _ToolCalls;
            set => _ToolCalls = value;
        }

        /// <summary>
        /// The identifier of the tool call this message is a result for, or null if not a tool result.
        /// </summary>
        [JsonPropertyName("toolCallId")]
        public string? ToolCallId
        {
            get => _ToolCallId;
            set => _ToolCallId = value;
        }

        /// <summary>Opaque provider continuation output, including encrypted reasoning. Persist and replay unchanged.</summary>
        [JsonPropertyName("providerState")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public System.Text.Json.JsonElement? ProviderState { get; set; }

        /// <summary>Optional display-only metrics for this response, retained across transcript reloads.</summary>
        [JsonPropertyName("telemetry")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public MessageTelemetry? Telemetry { get; set; }

        /// <summary>A transcript-only notice, excluded from model context.</summary>
        [JsonPropertyName("displayOnly")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool DisplayOnly { get; set; }

        /// <summary>
        /// Where a user message came from when mux, not the person, added it inside a turn: one of the
        /// <see cref="ConversationMessageOrigins"/> values. Null (the default) for a prompt the person typed and
        /// for every other role. A rewind (<c>/retry</c>, <c>/undo --conversation</c>) treats only a user message
        /// with no origin as the start of a turn.
        /// </summary>
        [JsonPropertyName("origin")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Origin { get; set; }
        /// <summary>
        /// True for a user message sent into a running turn (steering) rather than as a new prompt. Default false. The
        /// same fact as <see cref="Origin"/> being <see cref="ConversationMessageOrigins.Steering"/>: setting true sets
        /// that origin; setting false changes nothing, so a reader that sees only one of the two fields never loses the
        /// other. Written to JSON for older readers.
        /// </summary>
        [JsonPropertyName("steering")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Steering
        {
            get => string.Equals(Origin, ConversationMessageOrigins.Steering, System.StringComparison.Ordinal);
            set
            {
                if (value) Origin = ConversationMessageOrigins.Steering;
            }
        }

        /// <summary>Creates the portable transcript entry for an endpoint selection.</summary>
        public static ConversationMessage ModelSwitch(string endpoint, string model) => new ConversationMessage
        {
            Role = RoleEnum.System,
            Content = $"Switched to endpoint {endpoint} ({model})",
            DisplayOnly = true
        };

        #endregion
    }
}
