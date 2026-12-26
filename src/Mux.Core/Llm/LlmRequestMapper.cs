namespace Mux.Core.Llm
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Pp = PolyPrompt.Models;

    /// <summary>
    /// Maps mux conversation messages, tool definitions, tool calls, and reasoning settings to and from PolyPrompt's
    /// tool-chat models. Stateless and thread safe.
    /// </summary>
    internal static class LlmRequestMapper
    {
        /// <summary>
        /// Builds the tool-chat request for a conversation. The conversation itself is never mutated.
        /// </summary>
        /// <param name="endpoint">The endpoint whose model, token limit, and reasoning settings apply. Must not be null.</param>
        /// <param name="messages">The conversation messages. Display-only messages are left out. Must not be null.</param>
        /// <param name="tools">The tool definitions available to the model. Must not be null.</param>
        /// <returns>The request.</returns>
        internal static Pp.ToolChatRequest BuildRequest(EndpointConfig endpoint, List<ConversationMessage> messages, List<ToolDefinition> tools)
        {
            Pp.ReasoningEffort? reasoning = MapReasoningEffort(endpoint.ReasoningEffort);

            // On the OpenAI Responses API (openai and azure-openai) PolyPrompt takes an exact effort value from
            // ResponsesApiCompletionOptions.ReasoningEffortValue rather than ReasoningEffort.OpenAiValue (which only
            // Chat Completions servers read), so carry the endpoint's openAiValue override there as well.
            string? responsesEffortValue = reasoning != null
                && (endpoint.AdapterType == AdapterTypeEnum.OpenAi || endpoint.AdapterType == AdapterTypeEnum.AzureOpenAi)
                ? reasoning.OpenAiValue
                : null;
            Pp.CompletionOptions options = string.IsNullOrWhiteSpace(responsesEffortValue)
                ? new Pp.CompletionOptions()
                : new PolyPrompt.Options.ResponsesApiCompletionOptions { ReasoningEffortValue = responsesEffortValue };
            options.Model = string.IsNullOrWhiteSpace(endpoint.Model) ? null : endpoint.Model;
            options.MaxTokens = endpoint.MaxTokens;

            if (reasoning != null)
            {
                options.ReasoningEffort = reasoning;
            }

            Pp.ToolChatRequest request = new Pp.ToolChatRequest
            {
                Options = options
            };

            // Gemini's functionResponse must carry the name of the function that was called, but mux's tool
            // messages record only the call id, so resolve each result's name from the assistant tool calls.
            Dictionary<string, string> toolNamesById = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (ConversationMessage message in messages)
            {
                if (message.Role != RoleEnum.Assistant || message.ToolCalls == null) continue;
                foreach (ToolCall toolCall in message.ToolCalls)
                {
                    if (!string.IsNullOrEmpty(toolCall.Id) && !string.IsNullOrEmpty(toolCall.Name))
                    {
                        toolNamesById[toolCall.Id] = toolCall.Name;
                    }
                }
            }

            foreach (ConversationMessage message in messages)
            {
                if (!message.DisplayOnly) request.Messages.Add(MapMessage(message, toolNamesById));
            }

            foreach (ToolDefinition tool in tools)
            {
                request.Tools.Add(Pp.ToolDefinition.Function(
                    tool.Name,
                    tool.Description,
                    ConvertSchema(tool.ParametersSchema)));
            }

            request.ToolChoice = tools.Count > 0 ? "auto" : "none";
            return request;
        }

        /// <summary>
        /// Maps the tool calls of a PolyPrompt response to mux tool calls.
        /// </summary>
        /// <param name="toolCalls">The response's tool calls, or null.</param>
        /// <returns>The mapped calls, or null when there are none.</returns>
        internal static List<ToolCall>? MapToolCallsToMux(List<Pp.ToolCall>? toolCalls)
        {
            if (toolCalls == null || toolCalls.Count == 0)
            {
                return null;
            }

            List<ToolCall> mapped = new List<ToolCall>();
            foreach (Pp.ToolCall call in toolCalls)
            {
                mapped.Add(new ToolCall
                {
                    Id = call.Id ?? string.Empty,
                    Name = call.Name,
                    Arguments = call.ArgumentsJson,
                    ThoughtSignature = call.ThoughtSignature
                });
            }

            return mapped;
        }

        private static Pp.ReasoningEffort? MapReasoningEffort(ReasoningEffortConfig? config)
        {
            if (config == null || !config.Level.HasValue)
            {
                return null;
            }

            Pp.ReasoningEffort effort = new Pp.ReasoningEffort(MapReasoningLevel(config.Level.Value));
            if (!string.IsNullOrWhiteSpace(config.OpenAiValue)) effort.OpenAiValue = config.OpenAiValue;
            if (config.GeminiThinkingBudget.HasValue) effort.GeminiThinkingBudget = config.GeminiThinkingBudget.Value;
            if (!string.IsNullOrWhiteSpace(config.OllamaThink)) effort.OllamaThink = config.OllamaThink;
            return effort;
        }

        private static Pp.ReasoningEffortLevel MapReasoningLevel(ReasoningLevelEnum level)
        {
            switch (level)
            {
                case ReasoningLevelEnum.Minimal: return Pp.ReasoningEffortLevel.Minimal;
                case ReasoningLevelEnum.Low: return Pp.ReasoningEffortLevel.Low;
                case ReasoningLevelEnum.Medium: return Pp.ReasoningEffortLevel.Medium;
                case ReasoningLevelEnum.High: return Pp.ReasoningEffortLevel.High;
                case ReasoningLevelEnum.XHigh: return Pp.ReasoningEffortLevel.XHigh;
                case ReasoningLevelEnum.Max: return Pp.ReasoningEffortLevel.Max;
                case ReasoningLevelEnum.None: return Pp.ReasoningEffortLevel.None;
                default: return Pp.ReasoningEffortLevel.Medium;
            }
        }

        private static Pp.ChatMessage MapMessage(ConversationMessage message, Dictionary<string, string> toolNamesById)
        {
            switch (message.Role)
            {
                case RoleEnum.System:
                    return Pp.ChatMessage.System(message.Content ?? string.Empty);
                case RoleEnum.User:
                    return Pp.ChatMessage.User(message.Content ?? string.Empty);
                case RoleEnum.Assistant:
                    return new Pp.ChatMessage
                    {
                        Role = "assistant",
                        Content = message.Content,
                        ToolCalls = MapToolCallsToPoly(message.ToolCalls),
                        ProviderState = message.ProviderState?.Clone()
                    };
                case RoleEnum.Tool:
                    return new Pp.ChatMessage
                    {
                        Role = "tool",
                        ToolCallId = message.ToolCallId,
                        ToolName = message.ToolCallId != null && toolNamesById.TryGetValue(message.ToolCallId, out string? toolName) ? toolName : null,
                        Content = message.Content
                    };
                default:
                    return Pp.ChatMessage.User(message.Content ?? string.Empty);
            }
        }

        private static List<Pp.ToolCall> MapToolCallsToPoly(List<ToolCall>? toolCalls)
        {
            List<Pp.ToolCall> mapped = new List<Pp.ToolCall>();
            if (toolCalls == null)
            {
                return mapped;
            }

            foreach (ToolCall call in toolCalls)
            {
                mapped.Add(new Pp.ToolCall
                {
                    Id = call.Id,
                    Name = call.Name,
                    ArgumentsJson = string.IsNullOrEmpty(call.Arguments) ? "{}" : call.Arguments,
                    ThoughtSignature = call.ThoughtSignature
                });
            }

            return mapped;
        }

        private static Dictionary<string, object> ConvertSchema(object? schema)
        {
            if (schema is Dictionary<string, object> dictionary)
            {
                return dictionary;
            }

            if (schema == null)
            {
                return new Dictionary<string, object>();
            }

            try
            {
                string json = JsonSerializer.Serialize(schema);
                Dictionary<string, object>? parsed = JsonSerializer.Deserialize<Dictionary<string, object>>(json);
                return parsed ?? new Dictionary<string, object>();
            }
            catch (Exception)
            {
                return new Dictionary<string, object>();
            }
        }
    }
}
