namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Prompting;
    using Mux.Core.Settings;

    /// <summary>
    /// Measures the active conversation against the endpoint's context budget and compacts it before a model call when
    /// it no longer fits: by summary (a side call to the model), by trimming older messages, or by both.
    /// <para>Thread safety: not thread-safe; one instance per agent loop, used from the run's loop.</para>
    /// </summary>
    internal sealed class InRunCompactor
    {
        #region Private-Members

        private const int InRunCompactionTargetPercent = 60;
        private const int InRunProtectedTailMessageCount = 6;
        private static readonly string SyntheticSummaryPrefix = PromptCatalog.SyntheticSummaryPrefix;

        private readonly AgentLoopOptions _Options;
        private readonly RunRoutingState _Routing;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="InRunCompactor"/> class.
        /// </summary>
        /// <param name="options">The run's options, read at each call.</param>
        /// <param name="routing">The run's routing state; it chooses the endpoint for the summary call.</param>
        internal InRunCompactor(AgentLoopOptions options, RunRoutingState routing)
        {
            _Options = options;
            _Routing = routing;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Estimates the conversation and tool definitions against the endpoint's context window.
        /// </summary>
        /// <param name="conversation">The active conversation.</param>
        /// <param name="allTools">The tool definitions sent with it.</param>
        /// <returns>The budget snapshot.</returns>
        internal ContextBudgetSnapshot GetContextBudgetSnapshot(
            List<ConversationMessage> conversation,
            List<ToolDefinition> allTools)
        {
            ContextWindowManager manager = new ContextWindowManager(
                _Options.Endpoint.ContextWindow,
                _Options.TokenEstimationRatio,
                _Options.ContextWindowSafetyMarginPercent);

            return manager.GetBudgetSnapshot(
                systemPrompt: null,
                messages: conversation,
                tools: allTools,
                reservedOutputTokens: _Options.Endpoint.MaxTokens,
                warningThresholdPercent: _Options.ContextWarningThresholdPercent);
        }

        /// <summary>
        /// The share of the usable input limit the conversation takes, in percent.
        /// </summary>
        /// <param name="conversation">The active conversation.</param>
        /// <param name="allTools">The tool definitions sent with it.</param>
        /// <returns>The percentage, or null when there is no usable limit.</returns>
        internal double? ContextPercent(List<ConversationMessage> conversation, List<ToolDefinition> allTools)
        {
            ContextBudgetSnapshot snapshot = GetContextBudgetSnapshot(conversation, allTools);
            return snapshot.UsableInputLimit <= 0 ? null : 100.0 * snapshot.UsedTokens / snapshot.UsableInputLimit;
        }

        /// <summary>
        /// Checks the conversation before a model call and compacts it when it is over the limit.
        /// </summary>
        /// <param name="conversation">The active conversation; replaced when it was compacted.</param>
        /// <param name="allTools">The tool definitions sent with it.</param>
        /// <param name="trigger">Why the check runs (<c>preflight</c> or <c>iteration</c>), reported on the status event.</param>
        /// <param name="cancellationToken">Cancels the summary call.</param>
        /// <param name="shouldAbort">True when the conversation still does not fit and the run must stop.</param>
        /// <param name="compactionCountDelta">1 when the conversation was compacted; otherwise 0.</param>
        /// <returns>The events to yield, in order.</returns>
        internal List<AgentEvent> PrepareConversationForModelCall(
            ref List<ConversationMessage> conversation,
            List<ToolDefinition> allTools,
            string trigger,
            CancellationToken cancellationToken,
            out bool shouldAbort,
            out int compactionCountDelta)
        {
            shouldAbort = false;
            compactionCountDelta = 0;

            List<AgentEvent> events = new List<AgentEvent>();
            ContextBudgetSnapshot snapshot = GetContextBudgetSnapshot(conversation, allTools);
            string warningLevel = AgentLoopContextHelpers.GetWarningLevel(snapshot);

            if (!string.Equals(warningLevel, "ok", StringComparison.Ordinal))
            {
                events.Add(AgentLoopContextHelpers.CreateContextStatusEvent(snapshot, conversation.Count, trigger));
            }

            if (!snapshot.IsOverLimit)
            {
                return events;
            }

            if (!_Options.AutoCompactEnabled)
            {
                events.Add(AgentLoopContextHelpers.CreateContextLimitExceededError(snapshot, "automatic compaction is disabled"));
                shouldAbort = true;
                return events;
            }

            List<ConversationMessage> compactedConversation = new List<ConversationMessage>(conversation);
            long compactionStart = Stopwatch.GetTimestamp();
            Activity? compactionActivity = MuxTelemetry.StartActivity("stage:compaction");
            MuxTelemetry.SetTag(compactionActivity, MuxTelemetryNames.LabelStrategy, _Options.CompactionStrategy);
            ContextCompactedEvent? compactionEvent;
            List<ConversationMessage> workingConversation;
            string failureDetail;
            try
            {
                compactionEvent = TryCompactActiveConversation(
                    compactedConversation,
                    allTools,
                    snapshot,
                    cancellationToken,
                    out workingConversation,
                    out failureDetail);
            }
            catch (Exception ex)
            {
                MuxTelemetry.RecordException(compactionActivity, ex);
                MuxTelemetry.Stop(compactionActivity);
                MuxTelemetry.RecordAgentStage(MuxTelemetryNames.StageCompaction, MuxTelemetryNames.OutcomeError, MuxTelemetry.SecondsSince(compactionStart));
                throw;
            }

            string compactionOutcome = compactionEvent == null ? MuxTelemetryNames.OutcomeFailure : MuxTelemetryNames.OutcomeSuccess;
            if (compactionEvent == null) MuxTelemetry.SetError(compactionActivity, "compaction_failed", failureDetail);
            else MuxTelemetry.SetOk(compactionActivity);
            MuxTelemetry.Stop(compactionActivity);
            MuxTelemetry.RecordAgentStage(MuxTelemetryNames.StageCompaction, compactionOutcome, MuxTelemetry.SecondsSince(compactionStart));

            if (compactionEvent == null)
            {
                events.Add(AgentLoopContextHelpers.CreateContextLimitExceededError(snapshot, failureDetail));
                shouldAbort = true;
                return events;
            }

            conversation = workingConversation;
            compactionCountDelta = 1;

            ContextBudgetSnapshot afterSnapshot = GetContextBudgetSnapshot(conversation, allTools);
            events.Add(compactionEvent);
            events.Add(AgentLoopContextHelpers.CreateContextStatusEvent(afterSnapshot, conversation.Count, "post_compaction"));

            if (afterSnapshot.IsOverLimit)
            {
                events.Add(AgentLoopContextHelpers.CreateContextLimitExceededError(afterSnapshot, "active conversation still exceeds the usable context budget after compaction"));
                shouldAbort = true;
            }

            return events;
        }

        /// <summary>
        /// Copies an endpoint for a summary call: same credentials and provider settings, no tools, temperature 0, and at
        /// most 2048 output tokens.
        /// </summary>
        /// <param name="endpoint">The endpoint to copy; not modified.</param>
        /// <returns>The copy.</returns>
        internal static EndpointConfig CreateSidecarEndpoint(EndpointConfig endpoint)
        {
            // A full copy keeps the credentials and provider settings (API key, region, project, API version, auth
            // placement) the sidecar call needs; only the sampling and tool settings are tuned for summarizing.
            EndpointConfig sidecarEndpoint = endpoint.Clone();
            sidecarEndpoint.ReasoningEffort = null;
            sidecarEndpoint.ShowThinking = false;
            sidecarEndpoint.Quirks ??= Defaults.QuirksForAdapter(sidecarEndpoint.AdapterType);
            sidecarEndpoint.Quirks.SupportsTools = false;
            sidecarEndpoint.Quirks.EnableMalformedToolCallRecovery = false;
            sidecarEndpoint.Temperature = 0.0;
            sidecarEndpoint.MaxTokens = Math.Min(sidecarEndpoint.MaxTokens, 2048);
            return sidecarEndpoint;
        }

        #endregion

        #region Private-Methods

        private ContextCompactedEvent? TryCompactActiveConversation(
            List<ConversationMessage> conversation,
            List<ToolDefinition> allTools,
            ContextBudgetSnapshot snapshot,
            CancellationToken cancellationToken,
            out List<ConversationMessage> compactedConversation,
            out string failureDetail)
        {
            compactedConversation = new List<ConversationMessage>(conversation);
            failureDetail = "no older active conversation messages were eligible for in-run compaction";

            bool usedSummary = false;
            bool usedTrim = false;
            List<ConversationMessage> workingConversation = new List<ConversationMessage>(conversation);

            if (string.Equals(_Options.CompactionStrategy, "summary", StringComparison.Ordinal))
            {
                if (TryCreateSummaryCompactedConversation(
                    workingConversation,
                    cancellationToken,
                    out List<ConversationMessage> summaryConversation,
                    out string? summaryFailure))
                {
                    workingConversation = summaryConversation;
                    usedSummary = true;
                }
                else if (!string.IsNullOrWhiteSpace(summaryFailure))
                {
                    failureDetail = $"summary-based in-run compaction failed: {summaryFailure}";
                }
            }

            ContextBudgetSnapshot postSummarySnapshot = GetContextBudgetSnapshot(workingConversation, allTools);
            if (string.Equals(_Options.CompactionStrategy, "trim", StringComparison.Ordinal) || postSummarySnapshot.IsOverLimit)
            {
                ConversationTrimResult trimResult = TrimActiveConversationToTarget(workingConversation, allTools, postSummarySnapshot);
                if (trimResult.DidTrim)
                {
                    workingConversation = trimResult.CompactedHistory;
                    usedTrim = true;
                }
                else if (!usedSummary)
                {
                    return null;
                }
            }

            ContextBudgetSnapshot finalSnapshot = GetContextBudgetSnapshot(workingConversation, allTools);
            if (!usedSummary && !usedTrim)
            {
                return null;
            }

            compactedConversation = workingConversation;
            return new ContextCompactedEvent
            {
                Scope = "active_conversation",
                Mode = "auto",
                Strategy = usedSummary && usedTrim
                    ? "summary+trim"
                    : (usedSummary ? "summary" : "trim"),
                MessagesBefore = conversation.Count,
                MessagesAfter = workingConversation.Count,
                EstimatedTokensBefore = snapshot.UsedTokens,
                EstimatedTokensAfter = finalSnapshot.UsedTokens,
                SummaryCreated = usedSummary,
                Reason = "Active conversation exceeded the usable context budget before a model call."
            };
        }

        private ConversationTrimResult TrimActiveConversationToTarget(
            List<ConversationMessage> conversation,
            List<ToolDefinition> allTools,
            ContextBudgetSnapshot snapshot)
        {
            int targetUsedTokens = Math.Max(
                1,
                (int)(snapshot.UsableInputLimit * (InRunCompactionTargetPercent / 100.0)));

            ConversationTrimResult trimResult = ConversationTrimCompactor.TrimToTarget(
                conversation,
                _Options.CompactionPreserveTurns,
                targetUsedTokens,
                candidateHistory => GetContextBudgetSnapshot(candidateHistory, allTools).UsedTokens);

            ContextBudgetSnapshot postPlannerSnapshot = GetContextBudgetSnapshot(trimResult.CompactedHistory, allTools);
            if (!postPlannerSnapshot.IsOverLimit)
            {
                return trimResult;
            }

            return EmergencyTrimActiveConversation(trimResult.CompactedHistory, allTools, targetUsedTokens);
        }

        private ConversationTrimResult EmergencyTrimActiveConversation(
            List<ConversationMessage> conversation,
            List<ToolDefinition> allTools,
            int targetUsedTokens)
        {
            List<ConversationMessage> result = new List<ConversationMessage>(conversation);
            int usedTokensBefore = GetContextBudgetSnapshot(result, allTools).UsedTokens;
            int protectedPrefixCount = AgentLoopContextHelpers.GetLeadingSystemMessageCount(result);

            while (GetContextBudgetSnapshot(result, allTools).UsedTokens > targetUsedTokens)
            {
                int latestUserIndex = AgentLoopContextHelpers.FindLastUserIndex(result);
                int protectedTailStart = Math.Max(protectedPrefixCount, result.Count - InRunProtectedTailMessageCount);
                int removeIndex = -1;

                for (int i = protectedPrefixCount; i < result.Count; i++)
                {
                    bool isLatestUser = i == latestUserIndex;
                    bool isProtectedTail = i >= protectedTailStart;
                    if (!isLatestUser && !isProtectedTail)
                    {
                        removeIndex = i;
                        break;
                    }
                }

                if (removeIndex < 0)
                {
                    break;
                }

                result.RemoveAt(removeIndex);
            }

            int usedTokensAfter = GetContextBudgetSnapshot(result, allTools).UsedTokens;
            return new ConversationTrimResult
            {
                CompactedHistory = result,
                RemovedMessageCount = Math.Max(0, conversation.Count - result.Count),
                UsedTokensBefore = usedTokensBefore,
                UsedTokensAfter = usedTokensAfter,
                ReachedTarget = usedTokensAfter <= targetUsedTokens
            };
        }

        private bool TryCreateSummaryCompactedConversation(
            List<ConversationMessage> conversation,
            CancellationToken cancellationToken,
            out List<ConversationMessage> compactedConversation,
            out string? failureMessage)
        {
            int protectedPrefixCount = AgentLoopContextHelpers.GetLeadingSystemMessageCount(conversation);
            List<ConversationMessage> protectedPrefix = new List<ConversationMessage>();

            for (int i = 0; i < protectedPrefixCount; i++)
            {
                if (!AgentLoopContextHelpers.IsSyntheticSummaryMessage(conversation[i]))
                {
                    protectedPrefix.Add(conversation[i]);
                }
            }

            List<ConversationMessage> compactableConversation = conversation.Count > protectedPrefixCount
                ? conversation.GetRange(protectedPrefixCount, conversation.Count - protectedPrefixCount)
                : new List<ConversationMessage>();

            ConversationCompactionPlan plan = ConversationCompactionPlanner.CreatePlan(
                compactableConversation,
                _Options.CompactionPreserveTurns,
                SyntheticSummaryPrefix);

            if (!plan.CanCompact)
            {
                compactedConversation = new List<ConversationMessage>(conversation);
                failureMessage = null;
                return false;
            }

            try
            {
                string summary = GenerateCompactionSummary(plan.MessagesToCompact, cancellationToken);
                if (string.IsNullOrWhiteSpace(summary))
                {
                    compactedConversation = new List<ConversationMessage>(conversation);
                    failureMessage = "compaction produced no summary";
                    return false;
                }

                compactedConversation = new List<ConversationMessage>(protectedPrefix)
                {
                    new ConversationMessage
                    {
                        Role = RoleEnum.System,
                        Content = $"{SyntheticSummaryPrefix}{Environment.NewLine}{Environment.NewLine}{summary.Trim()}"
                    }
                };
                compactedConversation.AddRange(plan.MessagesToPreserve);
                failureMessage = null;
                return true;
            }
            catch (Exception ex)
            {
                compactedConversation = new List<ConversationMessage>(conversation);
                failureMessage = ex.Message;
                return false;
            }
        }

        private string GenerateCompactionSummary(List<ConversationMessage> messagesToCompact, CancellationToken cancellationToken)
        {
            string compactableDigest = AgentLoopContextHelpers.BuildConversationDigest(messagesToCompact, maxChars: 12000);
            string systemPrompt = string.IsNullOrWhiteSpace(_Options.CompactionSystemPrompt)
                ? PromptCatalog.DefaultFor("compaction.system")
                : _Options.CompactionSystemPrompt;
            string userPrompt =
                $"{PromptResolver.Shared.GetEffective("compaction.user")}{Environment.NewLine}{Environment.NewLine}{compactableDigest}";

            string summary = RunSidecarPromptAsync(systemPrompt, userPrompt, cancellationToken)
                .GetAwaiter()
                .GetResult();

            return summary.Trim();
        }

        private async Task<string> RunSidecarPromptAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken)
        {
            EndpointConfig sidecarEndpoint = CreateSidecarEndpoint(_Routing.SideCallEndpoint(Mux.Core.Endpoints.Routing.RoutingCallKinds.Compaction));
            using LlmClient client = new LlmClient(sidecarEndpoint, _Options.IgnoreCertErrors);
            client.OnRetry = _Options.OnRetry;

            ConversationMessage response = await client.SendAsync(
                new List<ConversationMessage>
                {
                    new ConversationMessage
                    {
                        Role = RoleEnum.System,
                        Content = systemPrompt
                    },
                    new ConversationMessage
                    {
                        Role = RoleEnum.User,
                        Content = userPrompt
                    }
                },
                new List<ToolDefinition>(),
                cancellationToken).ConfigureAwait(false);

            return response.Content?.Trim() ?? string.Empty;
        }

        #endregion
    }
}
