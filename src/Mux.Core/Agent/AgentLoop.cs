namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals;
    using Mux.Core.Enums;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Tools;

    /// <summary>
    /// Orchestrates the agent loop: sends messages to the LLM, processes tool calls,
    /// and yields events to the caller as an async stream.
    /// </summary>
    public class AgentLoop : IDisposable
    {
        #region Private-Members

        private AgentLoopOptions _Options;
        private LlmClient _LlmClient;
        private readonly Mux.Core.Plugins.HookRunner _HookRunner = new Mux.Core.Plugins.HookRunner();
        private const int MaxStopHookReentries = 3;
        private bool _Disposed = false;
        private List<ConversationMessage> _FinalConversation = new List<ConversationMessage>();
        private readonly Mux.Core.Interaction.InteractionToolProvider _Interaction;
        private readonly RunRoutingState _Routing;
        private readonly RunBoundaryEvents _BoundaryEvents;
        private readonly InRunCompactor _Compactor;
        private readonly AgentToolset _Toolset;
        private readonly ToolCallProcessor _ToolCallProcessor;
        private readonly RunUsageRecorder _RunUsage;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="AgentLoop"/> class.
        /// </summary>
        /// <param name="options">The configuration options for this agent loop.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
        public AgentLoop(AgentLoopOptions options)
        {
            _Options = options ?? throw new ArgumentNullException(nameof(options));
            _LlmClient = new LlmClient(options.Endpoint, options.IgnoreCertErrors);
            _LlmClient.OnRetry = options.OnRetry;
            _Routing = new RunRoutingState(options, _LlmClient);
            BuiltInToolRegistry toolRegistry = new BuiltInToolRegistry(options.MuxSettings, options.TaskPlan, options.Subagents, options.SubagentExecutor, options.Endpoint?.ContextWindow ?? 0);
            IApprovalRouter approvalRouter = ApprovalRouterFactory.Create(options);

            // Plan mode: read-only exploration that ends with exit_plan. The options object is per run (jobs and
            // surfaces build a fresh one), so forcing the posture and adding the guidance here affects only this run.
            if (options.PlanMode)
            {
                options.SandboxPosture = SandboxPostureEnum.ReadOnly;
                if ((options.SystemPrompt ?? string.Empty).IndexOf("# Plan mode", StringComparison.Ordinal) < 0)
                {
                    options.SystemPrompt = (options.SystemPrompt ?? string.Empty) + Mux.Core.Interaction.InteractionToolProvider.PlanModeGuidance;
                }
            }

            _Interaction = new Mux.Core.Interaction.InteractionToolProvider(options.AskUserFunc, options.ReviewPlanFunc, options.PlanMode);
            _BoundaryEvents = new RunBoundaryEvents(options, _Routing);
            _Compactor = new InRunCompactor(options, _Routing);
            _Toolset = new AgentToolset(options, toolRegistry, _Interaction);
            _ToolCallProcessor = new ToolCallProcessor(options, _Toolset, approvalRouter, _HookRunner, _Interaction);
            _RunUsage = new RunUsageRecorder(options, _Routing);
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// Error code reported when the repetition guard stops a model stuck repeating itself.
        /// </summary>
        public const string DegenerateOutputCode = "degenerate_output";

        /// <summary>
        /// The full conversation (system, user, assistant, and tool messages) as it stood when the most
        /// recent <see cref="RunAsync"/> enumeration completed. Empty until a run finishes. Callers that
        /// persist a resumable session read this after enumerating the event stream so the saved history
        /// is exactly what the loop produced, rather than a reconstruction from events.
        /// </summary>
        public IReadOnlyList<ConversationMessage> FinalConversation
        {
            get => _FinalConversation;
        }

        /// <summary>
        /// The run's <c>ask_user</c> and <c>exit_plan</c> tools, exposing the last plan presented and its review.
        /// </summary>
        public Mux.Core.Interaction.InteractionToolProvider Interaction
        {
            get => _Interaction;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Runs the agent loop for the given user prompt, yielding events as they occur.
        /// </summary>
        /// <param name="prompt">The user prompt to send to the LLM.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>An async sequence of <see cref="AgentEvent"/> instances representing the agent's activity.</returns>
        public async IAsyncEnumerable<AgentEvent> RunAsync(
            string prompt,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                throw new ArgumentException("Prompt cannot be null or empty.", nameof(prompt));

            // Telemetry wrapper: one "agent run" span per run plus the run-level metrics. The span nests under
            // whatever is current (a Watson request span, a job stage span). Async-iterator segments do not
            // carry AsyncLocal changes across yields, so the span is re-established as Activity.Current before
            // every inner MoveNextAsync; LLM, tool, and stage spans opened by the inner loop then nest under it.
            string runId = string.IsNullOrWhiteSpace(_Options.RunId) ? Guid.NewGuid().ToString("N") : _Options.RunId!;
            string callKind = _Options.UsageCallKind.ToString().ToLowerInvariant();
            Activity? runActivity = MuxTelemetry.StartActivity("agent run");
            MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrRunId, runId);
            MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrSessionId, _Options.SessionId);
            MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrJobId, _Options.JobId);
            MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrEndpointName, _Options.Endpoint.Name);
            MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.LabelProvider, ProviderName(_Options.Endpoint));
            MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrRequestModel, _Options.Endpoint.Model);
            MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.LabelCallKind, callKind);
            MuxTelemetry.AgentRunStarted();

            long startTimestamp = Stopwatch.GetTimestamp();
            string outcome = MuxTelemetryNames.OutcomeAbandoned;
            int iterations = 0;
            IAsyncEnumerator<AgentEvent> inner = RunCoreAsync(prompt, runId, cancellationToken).GetAsyncEnumerator(cancellationToken);

            try
            {
                while (true)
                {
                    if (runActivity != null) Activity.Current = runActivity;

                    bool moved;
                    try
                    {
                        moved = await inner.MoveNextAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        outcome = MuxTelemetryNames.OutcomeCancelled;
                        MuxTelemetry.SetError(runActivity, MuxTelemetryNames.OutcomeCancelled, "run cancelled");
                        throw;
                    }
                    catch (Exception ex)
                    {
                        outcome = MuxTelemetryNames.OutcomeFailed;
                        MuxTelemetry.RecordException(runActivity, ex);
                        throw;
                    }

                    if (!moved) break;

                    AgentEvent agentEvent = inner.Current;
                    if (agentEvent is RunCompletedEvent completed)
                    {
                        outcome = completed.Status;
                        iterations = completed.IterationsCompleted;
                        MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrIterations, completed.IterationsCompleted);
                        MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrToolCallCount, completed.ToolCallCount);
                        MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrInputTokens, completed.InputTokens);
                        MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.AttrOutputTokens, completed.OutputTokens);
                    }
                    else if (agentEvent is ErrorEvent errorEvent)
                    {
                        MuxTelemetry.RecordAgentError(errorEvent.Code);
                        runActivity?.AddEvent(new ActivityEvent(
                            "mux.agent.error",
                            DateTimeOffset.UtcNow,
                            new ActivityTagsCollection { { MuxTelemetryNames.LabelErrorType, MuxTelemetry.SanitizeCode(errorEvent.Code) } }));
                    }
                    else if (agentEvent is ContextCompactedEvent compactedEvent)
                    {
                        MuxTelemetry.RecordCompaction(compactedEvent.Strategy);
                    }

                    yield return agentEvent;
                }
            }
            finally
            {
                try { await inner.DisposeAsync().ConfigureAwait(false); } catch (Exception) { }

                if (string.Equals(outcome, MuxTelemetryNames.OutcomeAbandoned, StringComparison.Ordinal)
                    && cancellationToken.IsCancellationRequested)
                {
                    outcome = MuxTelemetryNames.OutcomeCancelled;
                }

                MuxTelemetry.SetTag(runActivity, MuxTelemetryNames.LabelOutcome, outcome);
                if (string.Equals(outcome, "completed", StringComparison.Ordinal)) MuxTelemetry.SetOk(runActivity);
                else if (runActivity != null && runActivity.Status == ActivityStatusCode.Unset) MuxTelemetry.SetError(runActivity, outcome, "run finished with outcome " + outcome);

                MuxTelemetry.RecordAgentRun(outcome, callKind, MuxTelemetry.SecondsSince(startTimestamp), iterations);
                MuxTelemetry.Stop(runActivity);
            }
        }

        private async IAsyncEnumerable<AgentEvent> RunCoreAsync(
            string prompt,
            string runId,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            AgentRunState run = new AgentRunState();
            StopHookGate stopHookGate = new StopHookGate(_HookRunner, MaxStopHookReentries);
            Mux.Core.Verify.VerifyStep? verifyStep = Mux.Core.Verify.VerifySettingsResolver.CreateStep(_Options, null);

            // 1. Build conversation
            List<ConversationMessage> conversation = BuildConversation(prompt);

            // 2. Merge tool definitions
            List<ToolDefinition> allTools = _Toolset.MergeToolDefinitions();
            ContextBudgetSnapshot initialSnapshot = _Compactor.GetContextBudgetSnapshot(conversation, allTools);

            yield return _BoundaryEvents.CreateStarted(runId, initialSnapshot);

            // Track the most recent per-call metrics so each iteration records only its own fresh call.
            LlmCallMetrics? previousCall = _LlmClient.LastCall;
            await _Routing.InitializeAsync(cancellationToken).ConfigureAwait(false);

            // 3. Enter loop
            for (int step = 0; step < _Options.MaxIterations; step++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                run.IterationCount = step + 1;
                foreach (RunSteeredEvent steered in SteeringDelivery.Deliver(_Options.Steering, conversation, run.IterationCount)) yield return steered;

                // Spend caps (limits.maxRunUsd / maxDailyUsd) stop the run before another priced call.
                string? spendStop = _Routing.Spend.CheckBeforeCall();
                if (spendStop != null)
                {
                    run.BudgetExceeded = true;
                    run.ErrorCount++;
                    yield return new ErrorEvent { Code = "spend_cap_reached", Message = spendStop };
                    break;
                }

                // Enforce the optional token budget before spending another model call. The estimate is
                // mux's own working-context estimate (backend-agnostic), not a provider billing figure.
                if (_Options.MaxTokenBudget.HasValue)
                {
                    ContextBudgetSnapshot budgetSnapshot = _Compactor.GetContextBudgetSnapshot(conversation, allTools);
                    if (budgetSnapshot.UsedTokens > _Options.MaxTokenBudget.Value)
                    {
                        run.BudgetExceeded = true;
                        run.ErrorCount++;
                        yield return new ErrorEvent
                        {
                            Code = "budget_exceeded",
                            Message = $"Estimated context tokens ({budgetSnapshot.UsedTokens}) exceeded the configured budget of {_Options.MaxTokenBudget.Value}. Stopping before the next model call."
                        };
                        break;
                    }
                }

                bool shouldAbortBeforeModelCall;
                List<AgentEvent> contextEvents = _Compactor.PrepareConversationForModelCall(
                    ref conversation,
                    allTools,
                    step == 0 ? "preflight" : "iteration",
                    cancellationToken,
                    out shouldAbortBeforeModelCall,
                    out int compactionDelta);

                foreach (AgentEvent contextEvent in contextEvents)
                {
                    if (contextEvent is ErrorEvent)
                    {
                        run.ErrorCount++;
                    }

                    yield return contextEvent;
                }

                run.CompactionCount += compactionDelta;

                if (shouldAbortBeforeModelCall)
                {
                    run.EndedOnError = true;
                    break;
                }

                // Routing rules pick the endpoint for this call; a change swaps the model client.
                RouteSelectedEvent? routeEvent = _Routing.BeforeCall(conversation, () => _Compactor.ContextPercent(conversation, allTools));
                _LlmClient = _Routing.Client;
                if (routeEvent != null) yield return routeEvent;

                // 3a. Stream LLM response, yielding text events immediately
                StringBuilder assistantTextBuilder = new StringBuilder();
                List<ToolCall> proposedToolCalls = new List<ToolCall>();
                string? streamErrorCode = null;
                bool repetitionGuard = _Options.MuxSettings?.RepetitionGuardEnabled ?? true;
                int nextRepetitionCheck = RepetitionDetector.SymbolWindow;
                ErrorEvent? degenerateError = null;
                long llmStageStart = Stopwatch.GetTimestamp();

                run.ModelCallCount++;
                await foreach (AgentEvent streamEvent in _LlmClient
                    .StreamAsync(conversation, allTools, cancellationToken)
                    .ConfigureAwait(false))
                {
                    // Yield text events immediately for real-time streaming
                    if (streamEvent is AssistantTextEvent textEvent)
                    {
                        assistantTextBuilder.Append(textEvent.Text);
                        run.AssistantTextChars += textEvent.Text.Length;
                        yield return streamEvent;

                        // Stop a model stuck repeating itself instead of letting it run to the token limit. Checked
                        // every 256 characters once there is enough text to judge.
                        if (repetitionGuard && assistantTextBuilder.Length >= nextRepetitionCheck)
                        {
                            nextRepetitionCheck = assistantTextBuilder.Length + 256;
                            if (RepetitionDetector.IsDegenerate(assistantTextBuilder, out string repetition))
                            {
                                degenerateError = new ErrorEvent
                                {
                                    Code = DegenerateOutputCode,
                                    Message = "The model's output degenerated into repetition (" + repetition + "), so the response was stopped."
                                };
                                break;
                            }
                        }
                    }
                    else if (streamEvent is ToolCallProposedEvent proposedEvent)
                    {
                        // Buffer tool calls for approval processing below
                        proposedToolCalls.Add(proposedEvent.ToolCall);
                    }
                    else
                    {
                        // Yield error events and others immediately
                        if (streamEvent is ErrorEvent errorEvent)
                        {
                            run.ErrorCount++;
                            streamErrorCode = errorEvent.Code;
                        }
                        yield return streamEvent;
                    }
                }

                if (degenerateError != null)
                {
                    // End the run here: a looping model's pending tool calls are not trusted.
                    proposedToolCalls.Clear();
                    run.ErrorCount++;
                    streamErrorCode = degenerateError.Code;
                    yield return degenerateError;
                }

                MuxTelemetry.RecordAgentStage(
                    MuxTelemetryNames.StageLlm,
                    streamErrorCode == null ? MuxTelemetryNames.OutcomeSuccess : streamErrorCode,
                    MuxTelemetry.SecondsSince(llmStageStart));

                // Record durable usage telemetry for this model call. Only fresh metrics (a call that
                // actually completed this iteration) are attached; a stream that errored before completing
                // is recorded as a failed call with its error code.
                LlmCallMetrics? completedCall = _LlmClient.LastCall;
                bool isFreshCall = completedCall != null && !ReferenceEquals(completedCall, previousCall);
                _RunUsage.RecordCallUsage(runId, run.IterationCount, isFreshCall ? completedCall : null, streamErrorCode);
                SpendStatusEvent? spendEvent = _Routing.AfterCall(isFreshCall ? completedCall : null);
                if (spendEvent != null) yield return spendEvent;
                run.ModelTiming.Add(isFreshCall ? completedCall : null);
                previousCall = completedCall;

                // Add assistant message to conversation history
                string assistantText = assistantTextBuilder.ToString();
                ConversationMessage assistantMessage = new ConversationMessage
                {
                    Role = RoleEnum.Assistant,
                    Content = string.IsNullOrEmpty(assistantText) ? null : assistantText,
                    ToolCalls = proposedToolCalls.Count > 0 ? proposedToolCalls : null,
                    ProviderState = streamErrorCode == null ? _LlmClient.LastProviderState?.Clone() : null
                };
                conversation.Add(assistantMessage);

                // 3c/3d. Check for tool calls
                if (proposedToolCalls.Count == 0)
                {
                    // A model call that failed with nothing left to run ends the run without an answer.
                    if (streamErrorCode != null)
                    {
                        run.EndedOnError = true;
                        break;
                    }

                    // Steering that arrived during the final answer is delivered at the next iteration, before the run ends.
                    if (_Options.Steering != null && _Options.Steering.PendingCount > 0) continue;

                    // The verify command runs after a run that changed files; a failure goes back to the model.
                    if (verifyStep != null && verifyStep.ShouldRun(run.FilesChangedSinceVerify))
                    {
                        run.FilesChangedSinceVerify = false;
                        yield return verifyStep.CreateStartedEvent();
                        System.Diagnostics.Stopwatch verifyStopwatch = System.Diagnostics.Stopwatch.StartNew();
                        Mux.Core.Verify.VerifyOutcome verifyOutcome = await verifyStep.RunAsync(cancellationToken).ConfigureAwait(false);
                        MuxTelemetry.RecordAgentStage(MuxTelemetryNames.StageVerify, verifyOutcome.Event.Passed ? MuxTelemetryNames.OutcomeSuccess : MuxTelemetryNames.OutcomeFailure, verifyStopwatch.Elapsed.TotalSeconds);
                        yield return verifyOutcome.Event;
                        if (verifyOutcome.HandBack)
                        {
                            conversation.Add(new ConversationMessage { Role = RoleEnum.User, Content = verifyOutcome.FeedbackMessage, Origin = ConversationMessageOrigins.Verify });
                            continue;
                        }
                    }

                    // Stop hooks run when the model finishes cleanly; one that exits 2 asks the model to keep going.
                    StopHookDecision stopDecision = await stopHookGate.EvaluateAsync(_Options.Hooks, _Options.SessionId, _Options.WorkingDirectory, assistantText, cancellationToken).ConfigureAwait(false);
                    foreach (AgentEvent stopEvent in stopDecision.Events) yield return stopEvent;
                    if (stopDecision.ContinueMessage == null) break;
                    conversation.Add(new ConversationMessage { Role = RoleEnum.User, Content = stopDecision.ContinueMessage, Origin = ConversationMessageOrigins.StopHook });
                    continue;
                }

                // 3e. Process each tool call
                foreach (ToolCall toolCall in proposedToolCalls)
                {
                    await foreach (AgentEvent toolEvent in _ToolCallProcessor.ProcessAsync(toolCall, conversation, run, cancellationToken).ConfigureAwait(false)) yield return toolEvent;
                }

                // 3f. Yield heartbeat
                yield return new HeartbeatEvent { StepNumber = step + 1 };

                // 3g. Loop back
            }

            // 4. Check if we exhausted iterations (a budget or spend cap stop is not an exhausted loop)
            if (conversation.Count > 0 && !run.BudgetExceeded)
            {
                ConversationMessage lastMessage = conversation[conversation.Count - 1];
                if (lastMessage.Role == RoleEnum.Tool)
                {
                    run.MaxIterationsReached = true;
                    run.ErrorCount++;
                    yield return new ErrorEvent
                    {
                        Code = "max_iterations_reached",
                        Message = $"Agent loop reached the maximum of {_Options.MaxIterations} iterations."
                    };
                }
            }

            stopwatch.Stop();
            ContextBudgetSnapshot finalSnapshot = _Compactor.GetContextBudgetSnapshot(conversation, allTools);
            _FinalConversation = conversation;

            yield return _BoundaryEvents.CreateCompleted(runId, run, finalSnapshot, stopwatch);
        }

        /// <summary>
        /// Releases the resources used by this <see cref="AgentLoop"/> instance.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        #endregion

        #region Private-Methods

        /// <summary>
        /// Releases the unmanaged resources and optionally the managed resources.
        /// </summary>
        /// <param name="disposing">True to release both managed and unmanaged resources.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_Disposed)
            {
                if (disposing)
                {
                    _LlmClient?.Dispose();
                    _Routing?.Dispose();
                }

                _Disposed = true;
            }
        }

        private List<ConversationMessage> BuildConversation(string prompt)
        {
            List<ConversationMessage> conversation = new List<ConversationMessage>();

            // System message
            if (!string.IsNullOrEmpty(_Options.SystemPrompt))
            {
                conversation.Add(new ConversationMessage
                {
                    Role = RoleEnum.System,
                    Content = _Options.SystemPrompt
                });
            }

            // Existing history
            foreach (ConversationMessage message in _Options.ConversationHistory)
            {
                if (!message.DisplayOnly) conversation.Add(message);
            }

            // New user message
            conversation.Add(new ConversationMessage
            {
                Role = RoleEnum.User,
                Content = prompt
            });

            return conversation;
        }

        private static string ProviderName(EndpointConfig endpoint)
        {
            return endpoint.AdapterType.ToString().ToLowerInvariant();
        }

        #endregion
    }
}
