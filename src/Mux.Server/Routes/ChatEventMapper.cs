namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using Mux.Core.Agent;
    using Mux.Core.Context;
    using Mux.Core.Interaction;
    using Mux.Core.Runs;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Projects agent events, resolved file mentions, and client answers into the dashboard chat's wire shapes:
    /// the Server-Sent Events a streamed run emits and the <see cref="AskUserResponse"/> the agent loop receives.
    /// Stateless and thread-safe.
    /// </summary>
    internal static class ChatEventMapper
    {
        private static readonly JsonSerializerOptions _Json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };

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
        /// The chat stream event for an agent event: named by the envelope's <c>eventType</c> and carrying the
        /// canonical envelope, byte for byte what <c>/v3.0/ws</c> subscribers receive for the same run. Empty text
        /// deltas are skipped.
        /// </summary>
        /// <param name="agentEvent">The agent event.</param>
        /// <returns>The event, or null when there is nothing to send.</returns>
        internal static ServerSentEvent? ToServerSentEvent(AgentEvent agentEvent)
        {
            if (agentEvent is AssistantTextEvent text && string.IsNullOrEmpty(text.Text)) return null;
            if (agentEvent is AssistantThinkingEvent thinking && string.IsNullOrEmpty(thinking.Text)) return null;
            Dictionary<string, object?> envelope = AgentEventSerializer.ToEnvelope(agentEvent, true);
            return new ServerSentEvent { Event = (string?)envelope["eventType"] ?? "message", Data = AgentEventSerializer.ToEnvelopeLine(agentEvent) };
        }

        /// <summary>
        /// <c>plan_proposed</c>: the plan a plan-mode run presented.
        /// </summary>
        /// <param name="proposal">The proposal.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToPlanEvent(PlanProposal proposal)
        {
            return Transport("plan_proposed", new ChatPlanProposedEvent { Plan = proposal.Plan, Steps = new List<string>(proposal.Steps), Text = proposal.ToText(), ExecutionPrompt = proposal.ToExecutionPrompt() });
        }

        /// <summary>
        /// A run lifecycle event the agent loop does not emit: <c>run_accepted</c> (first, so the client can cancel
        /// or subscribe) or <c>run_canceled</c> (terminal).
        /// </summary>
        /// <param name="name">The event name.</param>
        /// <param name="runId">The run id.</param>
        /// <param name="sessionId">The session id.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToRunEvent(string name, string runId, string sessionId)
        {
            return Transport(name, new ChatRunEvent { RunId = runId, SessionId = sessionId });
        }

        /// <summary>
        /// <c>steering_undelivered</c>: steering messages the run ended before delivering, for the client to send as prompts.
        /// </summary>
        /// <param name="runId">The run id.</param>
        /// <param name="messages">The undelivered messages, oldest first.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToSteeringUndeliveredEvent(string runId, IReadOnlyList<Mux.Core.Jobs.SteeringMessage> messages)
        {
            ChatSteeringUndeliveredEvent payload = new ChatSteeringUndeliveredEvent { RunId = runId };
            foreach (Mux.Core.Jobs.SteeringMessage message in messages)
            {
                payload.Messages.Add(new RunSteerReply { RunId = runId, SteeringId = message.Id, Text = message.Text, ReceivedUtc = message.ReceivedUtc });
            }

            return Transport("steering_undelivered", payload);
        }

        /// <summary>
        /// <c>attachments_resolved</c>: the files the prompt's <c>@</c> mentions attached.
        /// </summary>
        /// <param name="mentions">The resolved mentions.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToAttachmentsServerSentEvent(FileMentionResult mentions)
        {
            return Transport("attachments_resolved", ToAttachmentsEvent(mentions));
        }

        /// <summary>
        /// <c>turn_completed</c>: the turn was saved to the session; carries the reply and its timing.
        /// </summary>
        /// <param name="reply">The reply.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToCompletedEvent(ChatReply reply)
        {
            return Transport("turn_completed", reply);
        }

        /// <summary>
        /// The terminal <c>error</c> event of a failed stream, carrying an <c>ErrorResponse</c>.
        /// </summary>
        /// <param name="message">What failed.</param>
        /// <param name="runErrorCode">The run's own error code, or null. A run that stopped itself (a reached spend cap)
        /// keeps its code and message; anything else is reported as a model backend failure.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToErrorEvent(string message, string? runErrorCode = null)
        {
            bool runStop = string.Equals(runErrorCode, "spend_cap_reached", System.StringComparison.Ordinal);
            ErrorResponse error = runStop
                ? new ErrorResponse { Code = runErrorCode!, Message = message, RequestId = Security.RequestIdScope.Current }
                : new ErrorResponse { Code = Exceptions.ErrorCodes.UpstreamError, Message = "The model backend failed: " + message, RequestId = Security.RequestIdScope.Current };
            return Transport("error", error);
        }

        /// <summary>
        /// <c>approval_requested</c>, shaped exactly like the run's WebSocket frame.
        /// </summary>
        /// <param name="handle">The run.</param>
        /// <param name="toolCallId">The tool call id.</param>
        /// <param name="toolName">The tool name.</param>
        /// <param name="arguments">The arguments (JSON text).</param>
        /// <param name="seconds">The client-side auto-approve countdown.</param>
        /// <param name="matchedRule">The approval rule that asked for this prompt, or null.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToApprovalEvent(RunHandle handle, string toolCallId, string toolName, string arguments, int seconds, string? matchedRule = null)
        {
            Dictionary<string, object?> frame = RunFrame("approval_requested", handle);
            frame["toolCallId"] = toolCallId;
            frame["toolName"] = toolName;
            frame["arguments"] = arguments;
            frame["toolAutoApproveSeconds"] = seconds < 0 ? 0 : seconds;
            frame["suggestedPattern"] = Mux.Core.Approvals.Rules.ApprovalPatternSuggester.Suggest(toolName, arguments, null);
            frame["matchedRule"] = matchedRule;
            return new ServerSentEvent { Event = "approval_requested", Data = JsonSerializer.Serialize(frame, _Json) };
        }

        /// <summary>
        /// <c>ask_user</c>, shaped exactly like the run's WebSocket frame.
        /// </summary>
        /// <param name="handle">The run.</param>
        /// <param name="questionId">The question id.</param>
        /// <param name="question">The question.</param>
        /// <param name="timeoutSeconds">How long the run waits.</param>
        /// <returns>The event.</returns>
        internal static ServerSentEvent ToAskUserEvent(RunHandle handle, string questionId, AskUserRequest question, int timeoutSeconds)
        {
            Dictionary<string, object?> frame = RunFrame("ask_user", handle);
            frame["questionId"] = questionId;
            frame["question"] = question.Question;
            frame["kind"] = question.KindName;
            List<Dictionary<string, string>> options = new List<Dictionary<string, string>>();
            foreach (AskUserOption option in question.Options) options.Add(new Dictionary<string, string> { ["label"] = option.Label, ["description"] = option.Description });
            frame["options"] = options;
            frame["multiSelect"] = question.MultiSelect;
            frame["allowOther"] = true;
            frame["allowSkip"] = true;
            frame["timeoutSeconds"] = timeoutSeconds < 0 ? 0 : timeoutSeconds;
            return new ServerSentEvent { Event = "ask_user", Data = JsonSerializer.Serialize(frame, _Json) };
        }

        private static Dictionary<string, object?> RunFrame(string eventType, RunHandle handle)
        {
            return new Dictionary<string, object?>
            {
                ["contractVersion"] = AgentEventSerializer.ContractVersion,
                ["eventType"] = eventType,
                ["timestampUtc"] = DateTime.UtcNow,
                ["runId"] = handle.RunId,
                ["sessionId"] = handle.SessionId
            };
        }

        // Chat-only events: camelCase, nulls omitted, eventType first like every envelope.
        private static ServerSentEvent Transport(string eventType, object payload)
        {
            JsonObject result = new JsonObject { ["eventType"] = eventType };
            if (JsonSerializer.SerializeToNode(payload, payload.GetType(), _Json) is JsonObject body)
            {
                foreach (KeyValuePair<string, JsonNode?> property in body.ToList())
                {
                    body.Remove(property.Key);
                    result[property.Key] = property.Value;
                }
            }

            return new ServerSentEvent { Event = eventType, Data = result.ToJsonString() };
        }
    }
}
