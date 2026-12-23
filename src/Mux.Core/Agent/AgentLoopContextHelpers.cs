namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Prompting;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Core.Tools;

    /// <summary>
    /// Stateless helpers the agent loop uses to read a conversation's shape and report its context budget. Thread safe.
    /// </summary>
    internal static class AgentLoopContextHelpers
    {
        internal static bool IsSyntheticSummaryMessage(ConversationMessage message)
        {
            return message.Role == RoleEnum.System
                && !string.IsNullOrWhiteSpace(message.Content)
                && message.Content.StartsWith(PromptCatalog.SyntheticSummaryPrefix, StringComparison.Ordinal);
        }

        internal static string BuildConversationDigest(IEnumerable<ConversationMessage> messages, int maxChars)
        {
            StringBuilder sb = new StringBuilder();

            foreach (ConversationMessage message in messages)
            {
                if (string.IsNullOrWhiteSpace(message.Content) && (message.ToolCalls == null || message.ToolCalls.Count == 0))
                {
                    continue;
                }

                sb.Append('[');
                sb.Append(message.Role.ToString().ToLowerInvariant());
                sb.Append("] ");

                if (!string.IsNullOrWhiteSpace(message.Content))
                {
                    sb.Append(message.Content.Trim());
                }
                else if (message.ToolCalls != null && message.ToolCalls.Count > 0)
                {
                    sb.Append("tool calls: ");

                    for (int i = 0; i < message.ToolCalls.Count; i++)
                    {
                        if (i > 0)
                        {
                            sb.Append(", ");
                        }

                        sb.Append(message.ToolCalls[i].Name);
                    }
                }

                sb.AppendLine();
                sb.AppendLine();
            }

            string digest = sb.ToString().Trim();

            if (digest.Length <= maxChars)
            {
                return digest;
            }

            int half = Math.Max(1, (maxChars - 24) / 2);
            return digest.Substring(0, half).TrimEnd()
                + Environment.NewLine
                + PromptResolver.Shared.GetEffective("digest.truncation-marker")
                + Environment.NewLine
                + digest.Substring(Math.Max(0, digest.Length - half)).TrimStart();
        }

        internal static int GetLeadingSystemMessageCount(List<ConversationMessage> conversation)
        {
            int count = 0;

            while (count < conversation.Count && conversation[count].Role == RoleEnum.System)
            {
                count++;
            }

            return count;
        }

        internal static int FindLastUserIndex(List<ConversationMessage> conversation)
        {
            for (int i = conversation.Count - 1; i >= 0; i--)
            {
                if (conversation[i].Role == RoleEnum.User)
                {
                    return i;
                }
            }

            return -1;
        }

        internal static string GetWarningLevel(ContextBudgetSnapshot snapshot)
        {
            if (snapshot.IsOverLimit)
            {
                return "critical";
            }

            if (snapshot.IsApproachingLimit)
            {
                return "approaching";
            }

            return "ok";
        }

        internal static ContextStatusEvent CreateContextStatusEvent(ContextBudgetSnapshot snapshot, int messageCount, string trigger)
        {
            return new ContextStatusEvent
            {
                Scope = "active_conversation",
                EstimatedTokens = snapshot.UsedTokens,
                UsableInputLimit = snapshot.UsableInputLimit,
                RemainingTokens = snapshot.RemainingTokens,
                RemainingPercent = snapshot.UsableInputLimit <= 0
                    ? 0
                    : Math.Round((snapshot.RemainingTokens / (double)snapshot.UsableInputLimit) * 100.0, 1),
                WarningThresholdTokens = snapshot.WarningThresholdTokens,
                MessageCount = messageCount,
                Trigger = trigger,
                WarningLevel = GetWarningLevel(snapshot)
            };
        }

        internal static ErrorEvent CreateContextLimitExceededError(ContextBudgetSnapshot snapshot, string detail)
        {
            return new ErrorEvent
            {
                Code = "context_limit_exceeded",
                Message = $"Estimated context usage exceeds the usable limit ({snapshot.UsedTokens} / {snapshot.UsableInputLimit} tokens); {detail}."
            };
        }
    }
}
