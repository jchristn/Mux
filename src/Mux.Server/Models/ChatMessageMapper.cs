namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// Maps between the web <see cref="ChatMessageDto"/> and the core <see cref="ConversationMessage"/>,
    /// preserving tool-call structure in both directions so persisted transcripts stay full-fidelity.
    /// </summary>
    public static class ChatMessageMapper
    {
        /// <summary>Projects a core message to its DTO, carrying tool calls and tool-call id.</summary>
        /// <param name="message">The core message.</param>
        /// <returns>The DTO projection.</returns>
        public static ChatMessageDto ToDto(ConversationMessage message)
        {
            return new ChatMessageDto
            {
                Role = message.Role.ToWire(),
                Content = message.Content ?? string.Empty,
                DisplayOnly = message.DisplayOnly,
                Origin = message.Origin,
                Steering = message.Steering ? true : null,
                ProviderState = message.ProviderState?.Clone(),
                Reasoning = string.IsNullOrEmpty(message.Reasoning) ? null : message.Reasoning,
                ToolCalls = message.ToolCalls == null || message.ToolCalls.Count == 0
                    ? null
                    : message.ToolCalls.Select(tc => new ChatToolCallDto { Id = tc.Id ?? string.Empty, Name = tc.Name ?? string.Empty, Arguments = tc.Arguments ?? string.Empty, ThoughtSignature = tc.ThoughtSignature }).ToList(),
                Model = message.Telemetry?.Model,
                Stats = message.Telemetry == null ? null : new ChatStats
                {
                    TtftMs = message.Telemetry.TtftMs, StreamingMs = message.Telemetry.StreamingMs,
                    TotalMs = message.Telemetry.TotalMs, InputTokens = message.Telemetry.InputTokens,
                    OutputTokens = message.Telemetry.OutputTokens, TotalTokens = message.Telemetry.TotalTokens
                },
                ToolCallId = message.ToolCallId
            };
        }

        /// <summary>Builds a core message from its DTO, carrying tool calls and tool-call id.</summary>
        /// <param name="dto">The DTO.</param>
        /// <returns>The core message.</returns>
        public static ConversationMessage ToModel(ChatMessageDto dto)
        {
            return new ConversationMessage
            {
                Role = RoleEnumExtensions.ParseRole(dto.Role),
                Content = dto.Content ?? string.Empty,
                DisplayOnly = dto.DisplayOnly,
                Origin = string.IsNullOrWhiteSpace(dto.Origin) ? null : dto.Origin.Trim(),
                Steering = dto.Steering == true,
                ProviderState = dto.ProviderState?.Clone(),
                Reasoning = string.IsNullOrEmpty(dto.Reasoning) ? null : dto.Reasoning,
                ToolCalls = dto.ToolCalls == null || dto.ToolCalls.Count == 0
                    ? null
                    : dto.ToolCalls.Select(tc => new ToolCall { Id = tc.Id ?? string.Empty, Name = tc.Name ?? string.Empty, Arguments = tc.Arguments ?? string.Empty, ThoughtSignature = tc.ThoughtSignature }).ToList(),
                Telemetry = dto.Stats == null ? null : new MessageTelemetry
                {
                    Model = dto.Model ?? string.Empty,
                    TtftMs = dto.Stats.TtftMs, StreamingMs = dto.Stats.StreamingMs,
                    TotalMs = dto.Stats.TotalMs, InputTokens = dto.Stats.InputTokens,
                    OutputTokens = dto.Stats.OutputTokens, TotalTokens = dto.Stats.TotalTokens
                },
                ToolCallId = dto.ToolCallId
            };
        }

        /// <summary>Projects a list of core messages to DTOs.</summary>
        /// <param name="messages">The core messages.</param>
        /// <returns>The DTO list.</returns>
        public static List<ChatMessageDto> ToDtoList(IEnumerable<ConversationMessage> messages)
        {
            return messages.Select(ToDto).ToList();
        }

        /// <summary>Builds a list of core messages from DTOs.</summary>
        /// <param name="messages">The DTOs.</param>
        /// <returns>The core message list.</returns>
        public static List<ConversationMessage> ToModelList(IEnumerable<ChatMessageDto> messages)
        {
            return messages.Select(ToModel).ToList();
        }
    }
}
