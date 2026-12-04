namespace Mux.Server.Routes
{
    using System;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using Mux.Core.Runs;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// The routes a client uses to take part in a run's interactive prompts: what the caller may do about tool approvals
    /// (<c>GET /v3.0/api/chat/capabilities</c>), answering an <c>ask_user</c> question
    /// (<c>POST /v3.0/api/runs/{runId}/questions/{questionId}/answer</c>), and deciding a tool approval
    /// (<c>POST /v3.0/api/runs/{runId}/approvals/{toolCallId}</c>). A relayed approval while
    /// <c>cloud.allowRemoteToolApproval</c> is off is refused with the AUTHENTICATION.md denial body (AUTH-9).
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    internal sealed class ChatApprovalRoutes
    {
        #region Private-Members

        private readonly CloudRoutePolicy _Policy;
        private readonly RunRegistry _Runs;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="policy">Mux Cloud remote-approval policy.</param>
        /// <param name="runs">The run registry holding the pending approvals and questions.</param>
        /// <exception cref="ArgumentNullException">policy or runs is null.</exception>
        internal ChatApprovalRoutes(CloudRoutePolicy policy, RunRegistry runs)
        {
            _Policy = policy ?? throw new ArgumentNullException(nameof(policy));
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Register the capabilities, answer, and approve routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        internal void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, "/v3.0/api/chat/capabilities", RouteOperationEnum.Read, Documentation.ChatApiDoc.CapabilitiesGet, CapabilitiesAsync);
            routes.Add(HttpMethod.POST, "/v3.0/api/runs/{runId}/questions/{questionId}/answer", RouteOperationEnum.Execute, Documentation.ChatApiDoc.Answer, AnswerAsync);
            routes.Add(HttpMethod.POST, "/v3.0/api/runs/{runId}/approvals/{toolCallId}", RouteOperationEnum.Execute, Documentation.ChatApiDoc.Approve, ApproveAsync);
        }

        /// <summary>
        /// The approval capabilities for a caller.
        /// </summary>
        /// <param name="relayed">Whether the request came through the Mux Cloud relay.</param>
        /// <returns>The capabilities.</returns>
        internal ChatCapabilities Capabilities(bool relayed)
        {
            bool available = _Policy.AllowsInteractiveApproval(relayed);
            string reason = string.Empty;
            if (!available)
            {
                reason = relayed && !_Policy.AllowRemoteToolApproval ? "remote_approval_off" : "read_only";
            }

            return new ChatCapabilities { ToolApprovals = available, AutoApproveTools = available, Relayed = relayed, Reason = reason };
        }

        #endregion

        #region Private-Methods

        // What this caller may do about tool approvals: lets the dashboard enable or disable its auto-approve switch.
        // The run itself enforces the same rule, so this is informational only.
        private Task CapabilitiesAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, Capabilities(Api.Context(ctx).IsRelayed));
        }

        // ask_user has no side effects of its own (the model only receives the answer), so it is answerable through the
        // relay even when remote tool approval is off.
        private Task AnswerAsync(HttpContextBase ctx)
        {
            string runId = Api.Path(ctx, "runId");
            string questionId = Api.Path(ctx, "questionId");
            ChatAnswerRequest answer = Api.ReadJson<ChatAnswerRequest>(ctx);
            if (!_Runs.TryGet(runId, out RunHandle? handle) || handle == null
                || !handle.ResolveQuestion(questionId, ChatEventMapper.ToResponse(answer.Answers, answer.Other, answer.Skip)))
            {
                throw new ResourceNotFoundException("No pending question '" + questionId + "' on run '" + runId + "'.");
            }

            return Api.OkAsync(ctx, new RunPromptReply { RunId = runId, QuestionId = questionId });
        }

        // The streaming run is blocked awaiting this decision; resolving the pending completion source unblocks it.
        private Task ApproveAsync(HttpContextBase ctx)
        {
            string runId = Api.Path(ctx, "runId");
            string toolCallId = Api.Path(ctx, "toolCallId");
            if (!_Policy.AllowsApprovalDecision(Api.Context(ctx).IsRelayed))
            {
                throw new AccessDeniedException("This machine does not accept tool approvals through Mux Cloud (cloud.allowRemoteToolApproval is false).")
                {
                    Reason = "remote_tool_approval_disabled",
                    RequiredPermission = "cloud.allowRemoteToolApproval",
                    RequestType = "execute",
                    ResourceId = runId
                };
            }

            ChatApproveRequest decision = Api.ReadJson<ChatApproveRequest>(ctx);
            string verdict = (decision.Decision ?? "n").Trim().ToLowerInvariant();
            if (verdict != "y" && verdict != "always") verdict = "n";
            if (!_Runs.TryGet(runId, out RunHandle? handle) || handle == null || !handle.ResolveApproval(toolCallId, verdict))
            {
                throw new ResourceNotFoundException("No pending approval for tool call '" + toolCallId + "' on run '" + runId + "'.");
            }

            return Api.OkAsync(ctx, new RunPromptReply { RunId = runId, ToolCallId = toolCallId, Decision = verdict });
        }

        #endregion
    }
}
