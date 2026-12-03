namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using Mux.Core.Agent;
    using Mux.Core.Context;
    using Mux.Core.Interaction;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Projects agent events, resolved file mentions, and client answers into the dashboard chat's wire shapes:
    /// the Server-Sent Events a streamed run emits and the <see cref="AskUserResponse"/> the agent loop receives.
    /// Stateless and thread-safe.
    /// </summary>
    internal static class ChatEventMapper
    {
        /// <summary>
        /// Builds the ask_user answer the agent loop receives from a client's answer (labels, free text, or skip).
        /// </summary>
        /// <param name="answers">The chosen option labels; null or blank entries are ignored.</param>
        /// <param name="other">Free-text answer; null or blank means none.</param>
        /// <param name="skip">True to dismiss the question.</param>
        /// <returns>The response; dismissed when skipped or when nothing was chosen or typed.</returns>
        internal static AskUserResponse ToResponse(List<string>? answers, string? other, bool skip)
        {
            if (skip)
            {
                return AskUserResponse.Dismiss();
            }

            AskUserResponse response = new AskUserResponse();
            if (answers != null)
            {
                foreach (string label in answers)
                {
                    if (!string.IsNullOrWhiteSpace(label)) response.Selected.Add(label.Trim());
                }
            }

            response.OtherText = string.IsNullOrWhiteSpace(other) ? null : other!.Trim();
            if (response.Selected.Count == 0 && response.OtherText == null)
            {
                response.Dismissed = true;
            }

            return response;
        }

        /// <summary>
        /// Projects a resolved <c>@mention</c> set into the <c>attachments</c> event payload.
        /// </summary>
        /// <param name="mentions">The resolved mentions.</param>
        /// <returns>The attachments event.</returns>
        internal static ChatAttachmentsEvent ToAttachmentsEvent(FileMentionResult mentions)
        {
            ChatAttachmentsEvent result = new ChatAttachmentsEvent { TotalBytes = mentions.TotalBytes, Notes = new List<string>(mentions.Notes) };
            foreach (FileMentionAttachment attachment in mentions.Attachments)
            {
                result.Attached.Add(new ChatAttachmentDto
                {
                    Path = attachment.RelativePath,
                    Kind = attachment.Kind == FileMentionKindEnum.Directory ? "directory" : "file",
                    Bytes = attachment.Bytes,
                    Lines = attachment.Lines,
                    Inlined = attachment.Inlined
                });
            }

            foreach (string unresolved in mentions.Unresolved)
            {
                int split = unresolved.IndexOf(": ", StringComparison.Ordinal);
                result.Skipped.Add(split > 0
                    ? new ChatSkippedAttachmentDto { Path = unresolved.Substring(0, split), Reason = unresolved.Substring(split + 2) }
                    : new ChatSkippedAttachmentDto { Path = unresolved, Reason = string.Empty });
            }

            return result;
        }

        /// <summary>
        /// Maps an agent event to the Server-Sent Event the dashboard chat streams for it.
        /// </summary>
        /// <param name="agentEvent">The agent event.</param>
        /// <returns>The <c>token</c>, <c>thinking</c>, <c>tool</c>, or <c>compacted</c> event, or null when the
        /// event is not streamed (empty text deltas, errors, run completion, and every other event type).</returns>
        internal static ServerSentEvent? ToServerSentEvent(AgentEvent agentEvent)
        {
            switch (agentEvent)
            {
                case AssistantTextEvent textEvent:
                    if (string.IsNullOrEmpty(textEvent.Text)) return null;
                    return new ServerSentEvent { Event = "token", Data = JsonSerializer.Serialize(textEvent.Text) };
                case AssistantThinkingEvent thinkingEvent:
                    if (string.IsNullOrEmpty(thinkingEvent.Text)) return null;
                    return new ServerSentEvent { Event = "thinking", Data = JsonSerializer.Serialize(thinkingEvent.Text) };
                case ToolCallProposedEvent proposed:
                    return new ServerSentEvent { Event = "tool", Data = JsonSerializer.Serialize(new ChatToolEvent { Id = proposed.ToolCall.Id ?? string.Empty, Name = proposed.ToolCall.Name, Status = "running", Arguments = proposed.ToolCall.Arguments ?? string.Empty }) };
                case ToolCallCompletedEvent completed:
                    bool ok = completed.Result != null && completed.Result.Success;
                    string resultText = completed.Result?.Content ?? string.Empty;
                    bool truncated = resultText.Length > ChatToolEvent.MaxResultChars;
                    return new ServerSentEvent { Event = "tool", Data = JsonSerializer.Serialize(new ChatToolEvent { Id = completed.ToolCallId ?? string.Empty, Name = completed.ToolName, Status = ok ? "ok" : "fail", ElapsedMs = completed.ElapsedMs, Result = truncated ? resultText.Substring(0, ChatToolEvent.MaxResultChars) : resultText, ResultTruncated = truncated }) };
                case ContextCompactedEvent compacted:
                    return new ServerSentEvent
                    {
                        Event = "compacted",
                        Data = JsonSerializer.Serialize(new ChatCompactedEvent
                        {
                            MessagesBefore = compacted.MessagesBefore,
                            MessagesAfter = compacted.MessagesAfter,
                            EstimatedTokensBefore = compacted.EstimatedTokensBefore,
                            EstimatedTokensAfter = compacted.EstimatedTokensAfter,
                            SummaryCreated = compacted.SummaryCreated,
                            Strategy = compacted.Strategy,
                            Reason = compacted.Reason
                        })
                    };
                default:
                    return null;
            }
        }

        /// <summary>
        /// Builds the <c>plan</c> event for a plan-mode proposal.
        /// </summary>
        /// <param name="proposal">The plan the model presented with <c>exit_plan</c>.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToPlanEvent(PlanProposal proposal)
        {
            return new ServerSentEvent
            {
                Event = "plan",
                Data = JsonSerializer.Serialize(new { plan = proposal.Plan, steps = proposal.Steps, text = proposal.ToText(), executionPrompt = proposal.ToExecutionPrompt() })
            };
        }

        /// <summary>
        /// Builds a run-addressing event (<c>run</c> first, or <c>canceled</c> at the end).
        /// </summary>
        /// <param name="name">The event name.</param>
        /// <param name="runId">The run id.</param>
        /// <param name="sessionId">The session id.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToRunEvent(string name, string runId, string sessionId)
        {
            return new ServerSentEvent { Event = name, Data = JsonSerializer.Serialize(new ChatRunEvent { RunId = runId, SessionId = sessionId }) };
        }

        /// <summary>
        /// Builds the terminal <c>error</c> event for a backend failure.
        /// </summary>
        /// <param name="message">The failure message.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToErrorEvent(string message)
        {
            return new ServerSentEvent { Event = "error", Data = JsonSerializer.Serialize("The model backend failed: " + message) };
        }
    }
}
