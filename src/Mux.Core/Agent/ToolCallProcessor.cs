namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Runtime.CompilerServices;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Prompting;
    using Mux.Core.Tools;

    /// <summary>
    /// Takes one proposed tool call through governance, approval, the pre-tool-use hooks, execution, and the
    /// post-tool-use hooks, and adds the tool result the model reads to the conversation.
    /// <para>Thread safety: not thread-safe; one instance per agent loop, used from the run's loop.</para>
    /// </summary>
    internal sealed class ToolCallProcessor
    {
        #region Private-Members

        private readonly AgentLoopOptions _Options;
        private readonly AgentToolset _Toolset;
        private readonly IApprovalRouter _ApprovalRouter;
        private readonly Mux.Core.Plugins.HookRunner _HookRunner;
        private readonly Mux.Core.Interaction.InteractionToolProvider _Interaction;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ToolCallProcessor"/> class.
        /// </summary>
        /// <param name="options">The run's options, read at each call.</param>
        /// <param name="toolset">Classifies, governs, and executes the tools.</param>
        /// <param name="approvalRouter">Decides whether a call may run.</param>
        /// <param name="hookRunner">Runs the tool hooks.</param>
        /// <param name="interaction">The user's own channel, whose tools need no approval.</param>
        internal ToolCallProcessor(
            AgentLoopOptions options,
            AgentToolset toolset,
            IApprovalRouter approvalRouter,
            Mux.Core.Plugins.HookRunner hookRunner,
            Mux.Core.Interaction.InteractionToolProvider interaction)
        {
            _Options = options;
            _Toolset = toolset;
            _ApprovalRouter = approvalRouter;
            _HookRunner = hookRunner;
            _Interaction = interaction;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Processes one tool call, yielding its events as they occur.
        /// </summary>
        /// <param name="toolCall">The proposed call.</param>
        /// <param name="conversation">The active conversation; the tool result is added to it.</param>
        /// <param name="run">The run's counters; tool calls, errors, and changed files are counted here.</param>
        /// <param name="cancellationToken">Cancels the approval, the hooks, and the tool.</param>
        /// <returns>The events of this call, in order.</returns>
        internal async IAsyncEnumerable<AgentEvent> ProcessAsync(
            ToolCall toolCall,
            List<ConversationMessage> conversation,
            AgentRunState run,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            run.ToolCallCount++;

            // Yield proposed event
            yield return new ToolCallProposedEvent { ToolCall = toolCall };

            // Governance gate: enforce allow/deny lists and the sandbox posture before approval so a
            // tool the model should never have called (including one it hallucinated past the
            // advertised set) is refused without executing.
            string? governanceDenyReason = _Toolset.EvaluateToolGovernance(toolCall);
            if (governanceDenyReason != null)
            {
                MuxTelemetry.RecordApproval("policy_denied");
                MuxTelemetry.RecordToolCall(_Toolset.ToolKindOf(toolCall.Name), _Toolset.ToolLabelOf(toolCall.Name), MuxTelemetryNames.OutcomeDenied, -1);
                run.ErrorCount++;
                yield return new ErrorEvent
                {
                    Code = "tool_call_denied",
                    Message = governanceDenyReason
                };

                conversation.Add(new ConversationMessage
                {
                    Role = RoleEnum.Tool,
                    ToolCallId = toolCall.Id,
                    Content = JsonSerializer.Serialize(new { error = "tool_call_denied", message = governanceDenyReason })
                });
                yield break;
            }

            // Run through approval
            bool approved = false;
            string? permissionDenyMessage = null;
            ErrorEvent? approvalError = null;
            long approvalStart = Stopwatch.GetTimestamp();
            Activity? approvalActivity = MuxTelemetry.StartActivity("stage:approval");
            MuxTelemetry.SetTag(approvalActivity, MuxTelemetryNames.AttrToolName, toolCall.Name);
            MuxTelemetry.SetTag(approvalActivity, MuxTelemetryNames.AttrToolCallId, toolCall.Id);

            ApprovalRequest approvalRequest = new ApprovalRequest { JobId = _Options.JobId, ToolCallId = toolCall.Id, ToolName = toolCall.Name, ArgumentsSummary = toolCall.Arguments, MutationKind = _Toolset.ClassifyTool(toolCall.Name) };
            try
            {
                // ask_user and exit_plan are the user's own channel; asking permission to ask would be noise,
                // and a Deny policy must not silence them.
                approved = _Interaction.HasTool(toolCall.Name) || await _ApprovalRouter
                    .RequestApprovalAsync(
                        approvalRequest,
                        async (ApprovalRequest request, CancellationToken escalationToken) =>
                        {
                            if (_Options.PermissionPrompt != null)
                            {
                                PermissionPromptResult answer = await _Options.PermissionPrompt(request, escalationToken).ConfigureAwait(false);
                                if (!answer.Approved) permissionDenyMessage = answer.Message;
                                return answer.Approved ? ApprovalDecision.Approved : ApprovalDecision.Denied;
                            }

                            if (_Options.InteractiveApprovalPrompt != null)
                            {
                                int seconds = _Options.Endpoint?.ToolAutoApproveSeconds ?? _Options.MuxSettings?.ToolAutoApproveSeconds ?? 0;
                                string answer = await _Options.InteractiveApprovalPrompt(toolCall, seconds, escalationToken).ConfigureAwait(false);
                                escalationToken.ThrowIfCancellationRequested();
                                return ApprovalResponseParser.Apply(answer, request);
                            }

                            Func<ToolCall, Task<string>> promptFunc = _Options.PromptUserFunc ?? DefaultPromptUserFunc;
                            string response = await promptFunc(toolCall).ConfigureAwait(false);
                            return ApprovalResponseParser.Apply(response, request);
                        },
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                approvalError = new ErrorEvent
                {
                    Code = "approval_error",
                    Message = $"Approval check failed: {ex.Message}"
                };
                MuxTelemetry.RecordException(approvalActivity, ex);
            }

            string approvalDecision = approvalError != null ? MuxTelemetryNames.OutcomeError : (approved ? "approved" : "denied");
            MuxTelemetry.RecordApproval(approvalDecision);
            MuxTelemetry.RecordAgentStage(MuxTelemetryNames.StageApproval, approvalDecision, MuxTelemetry.SecondsSince(approvalStart));
            MuxTelemetry.SetTag(approvalActivity, MuxTelemetryNames.LabelDecision, approvalDecision);
            MuxTelemetry.SetTag(approvalActivity, MuxTelemetryNames.AttrApprovalRule, approvalRequest.MatchedRule);
            if (approvalError == null) MuxTelemetry.SetOk(approvalActivity);
            MuxTelemetry.Stop(approvalActivity);
            if (!approved && approvalError == null)
            {
                MuxTelemetry.RecordToolCall(_Toolset.ToolKindOf(toolCall.Name), _Toolset.ToolLabelOf(toolCall.Name), MuxTelemetryNames.OutcomeDenied, -1);
            }

            if (approvalError != null)
            {
                run.ErrorCount++;
                yield return approvalError;
                // Add an error tool result to conversation
                conversation.Add(new ConversationMessage
                {
                    Role = RoleEnum.Tool,
                    ToolCallId = toolCall.Id,
                    Content = JsonSerializer.Serialize(new { error = "approval_error", message = approvalError.Message })
                });
                yield break;
            }

            if (!approved)
            {
                run.ErrorCount++;
                permissionDenyMessage ??= approvalRequest.RuleDenyMessage;
                yield return new ErrorEvent
                {
                    Code = "tool_call_denied",
                    Message = permissionDenyMessage == null
                        ? $"Tool call '{toolCall.Name}' (id: {toolCall.Id}) was denied by the user."
                        : $"Tool call '{toolCall.Name}' (id: {toolCall.Id}) was denied: {permissionDenyMessage}"
                };

                // Add denial result to conversation
                conversation.Add(new ConversationMessage
                {
                    Role = RoleEnum.Tool,
                    ToolCallId = toolCall.Id,
                    Content = JsonSerializer.Serialize(new { error = "tool_call_denied", message = permissionDenyMessage ?? PromptResolver.Shared.GetEffective("result.tool_call_denied") })
                });
                yield break;
            }

            // Approved
            yield return new ToolCallApprovedEvent { ToolCallId = toolCall.Id, MatchedRule = approvalRequest.MatchedRule, SavedRule = approvalRequest.SavedRule, SaveError = approvalRequest.SaveError };

            // pre-tool-use hooks run after approval and before execution. Exit 2 blocks the call and its
            // stderr becomes the tool result; any other failure is a warning and the call goes ahead.
            string? hookBlockMessage = null;
            string hookBlockName = string.Empty;
            IReadOnlyList<Mux.Core.Plugins.HookDefinition> preHooks = _Options.Hooks != null
                ? _Options.Hooks.HooksFor(Mux.Core.Plugins.HookEventEnum.PreToolUse, toolCall.Name)
                : new List<Mux.Core.Plugins.HookDefinition>();
            if (preHooks.Count > 0)
            {
                IReadOnlyList<Mux.Core.Plugins.HookRunResult> preResults = await _HookRunner.RunHooksAsync(
                    preHooks,
                    Mux.Core.Plugins.HookEventEnum.PreToolUse,
                    Mux.Core.Plugins.ToolHookPayload.ForTool("PreToolUse", _Options.SessionId, _Options.WorkingDirectory, toolCall.Name, toolCall.Id, toolCall.Arguments, null, null),
                    _Options.WorkingDirectory,
                    cancellationToken).ConfigureAwait(false);
                foreach (Mux.Core.Plugins.HookRunResult preResult in preResults)
                {
                    if (AgentHookOutcomes.IsFeedback(preResult))
                    {
                        hookBlockMessage = AgentHookOutcomes.FirstNonEmpty(preResult.StdErr, preResult.StdOut, "A pre-tool-use hook blocked this call.");
                        hookBlockName = preResult.HookName;
                        break;
                    }

                    if (AgentHookOutcomes.IsWarning(preResult))
                    {
                        yield return AgentHookOutcomes.Warning("pre-tool-use", preResult, toolCall.Name, toolCall.Id);
                    }
                }
            }

            if (hookBlockMessage != null)
            {
                run.ErrorCount++;
                yield return new HookEvent
                {
                    HookEventName = "pre-tool-use",
                    HookName = hookBlockName,
                    Outcome = HookEvent.OutcomeBlocked,
                    ExitCode = 2,
                    ToolName = toolCall.Name,
                    ToolCallId = toolCall.Id,
                    Message = hookBlockMessage
                };
                yield return new ErrorEvent
                {
                    Code = "tool_call_blocked_by_hook",
                    Message = $"Tool call '{toolCall.Name}' (id: {toolCall.Id}) was blocked by hook '{hookBlockName}': {hookBlockMessage}"
                };

                ToolResult blockedResult = new ToolResult
                {
                    ToolCallId = toolCall.Id,
                    Success = false,
                    Content = JsonSerializer.Serialize(new { error = "tool_call_blocked_by_hook", hook = hookBlockName, message = hookBlockMessage })
                };
                yield return new ToolCallCompletedEvent
                {
                    ToolCallId = toolCall.Id,
                    ToolName = toolCall.Name,
                    Result = blockedResult,
                    ElapsedMs = 0
                };
                conversation.Add(new ConversationMessage
                {
                    Role = RoleEnum.Tool,
                    ToolCallId = toolCall.Id,
                    Content = blockedResult.Content
                });
                yield break;
            }

            // Execute the tool
            ToolResult result;
            int taskPlanVersionBefore = _Options.TaskPlan?.Version ?? 0;
            System.Diagnostics.Stopwatch toolStopwatch = System.Diagnostics.Stopwatch.StartNew();
            string toolKind = _Toolset.ToolKindOf(toolCall.Name);
            string toolOutcome = MuxTelemetryNames.OutcomeSuccess;
            Activity? toolActivity = MuxTelemetry.StartActivity("tool " + toolCall.Name);
            MuxTelemetry.SetTag(toolActivity, MuxTelemetryNames.AttrToolName, toolCall.Name);
            MuxTelemetry.SetTag(toolActivity, MuxTelemetryNames.AttrToolCallId, toolCall.Id);
            MuxTelemetry.SetTag(toolActivity, MuxTelemetryNames.LabelToolKind, toolKind);

            try
            {
                result = await _Toolset.ExecuteToolCallAsync(toolCall, cancellationToken).ConfigureAwait(false);
                if (!result.Success)
                {
                    toolOutcome = MuxTelemetryNames.OutcomeFailure;
                    MuxTelemetry.SetError(toolActivity, "tool_failure", "tool returned a failure result");
                }
                else
                {
                    MuxTelemetry.SetOk(toolActivity);
                }
            }
            catch (Exception ex)
            {
                toolOutcome = MuxTelemetryNames.OutcomeError;
                MuxTelemetry.RecordException(toolActivity, ex);
                result = new ToolResult
                {
                    ToolCallId = toolCall.Id,
                    Success = false,
                    Content = JsonSerializer.Serialize(new { error = "tool_execution_error", message = ex.Message })
                };
            }

            toolStopwatch.Stop();
            MuxTelemetry.Stop(toolActivity);
            MuxTelemetry.RecordToolCall(toolKind, _Toolset.ToolLabelOf(toolCall.Name), toolOutcome, toolStopwatch.Elapsed.TotalSeconds);
            MuxTelemetry.RecordAgentStage(MuxTelemetryNames.StageTool, toolOutcome, toolStopwatch.Elapsed.TotalSeconds);

            // post-tool-use hooks see the result; their stdout (exit 0) or stderr (exit 2) is appended to the
            // result the model reads and the completed event carries.
            IReadOnlyList<Mux.Core.Plugins.HookDefinition> postHooks = _Options.Hooks != null
                ? _Options.Hooks.HooksFor(Mux.Core.Plugins.HookEventEnum.PostToolUse, toolCall.Name)
                : new List<Mux.Core.Plugins.HookDefinition>();
            if (postHooks.Count > 0)
            {
                IReadOnlyList<Mux.Core.Plugins.HookRunResult> postResults = await _HookRunner.RunHooksAsync(
                    postHooks,
                    Mux.Core.Plugins.HookEventEnum.PostToolUse,
                    Mux.Core.Plugins.ToolHookPayload.ForTool("PostToolUse", _Options.SessionId, _Options.WorkingDirectory, toolCall.Name, toolCall.Id, toolCall.Arguments, result.Success, result.Content),
                    _Options.WorkingDirectory,
                    cancellationToken).ConfigureAwait(false);
                foreach (Mux.Core.Plugins.HookRunResult postResult in postResults)
                {
                    string? appended = null;
                    if (AgentHookOutcomes.IsFeedback(postResult))
                    {
                        appended = AgentHookOutcomes.FirstNonEmpty(postResult.StdErr, postResult.StdOut, string.Empty);
                    }
                    else if (postResult.Started && !postResult.TimedOut && postResult.ExitCode == 0)
                    {
                        appended = postResult.StdOut;
                    }
                    else
                    {
                        yield return AgentHookOutcomes.Warning("post-tool-use", postResult, toolCall.Name, toolCall.Id);
                    }

                    if (!string.IsNullOrWhiteSpace(appended))
                    {
                        result.Content = (result.Content ?? string.Empty) + "\n\n[hook " + postResult.HookName + "] " + appended.Trim();
                        yield return new HookEvent
                        {
                            HookEventName = "post-tool-use",
                            HookName = postResult.HookName,
                            Outcome = HookEvent.OutcomeAppended,
                            ExitCode = postResult.ExitCode,
                            ToolName = toolCall.Name,
                            ToolCallId = toolCall.Id,
                            Message = appended.Trim()
                        };
                    }
                }
            }

            if (result.Success && _Toolset.ClassifyTool(toolCall.Name) == ToolMutationKind.Mutating) run.FilesChangedSinceVerify = true;

            yield return new ToolCallCompletedEvent
            {
                ToolCallId = toolCall.Id,
                ToolName = toolCall.Name,
                Result = result,
                ElapsedMs = toolStopwatch.ElapsedMilliseconds
            };

            // A task tool mutates the per-job plan; surface the change as its own event so the TUI
            // checklist, the sidebar, and the jsonl contract all observe it.
            if (_Options.TaskPlan != null && _Options.TaskPlan.Version != taskPlanVersionBefore)
            {
                yield return new TaskPlanUpdatedEvent
                {
                    ChangeKind = _Options.TaskPlan.LastChangeKind,
                    ChangedTaskId = _Options.TaskPlan.LastChangedTaskId,
                    Tasks = _Options.TaskPlan.Snapshot()
                };
            }

            // Append tool result to conversation
            conversation.Add(new ConversationMessage
            {
                Role = RoleEnum.Tool,
                ToolCallId = toolCall.Id,
                Content = result.Content
            });
        }

        #endregion

        #region Private-Methods

        private static Task<string> DefaultPromptUserFunc(ToolCall toolCall)
        {
            return Task.FromResult("y");
        }

        #endregion
    }
}
