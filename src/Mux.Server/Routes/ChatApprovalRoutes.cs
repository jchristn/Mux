namespace Mux.Server.Routes
{
    using System;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using Mux.Core.Runs;
    using Mux.Server.Models;
    using WatsonWebserver;

    /// <summary>
    /// The routes a client uses to take part in a streamed run's interactive prompts: what the caller may do about
    /// tool approvals (<c>GET /v3.0/api/chat/capabilities</c>), answering an <c>ask_user</c> question
    /// (<c>POST /v3.0/api/chat/answer</c>), and deciding a tool approval (<c>POST /v3.0/api/chat/approve</c>).
    /// Thread-safe.
    /// </summary>
    internal sealed class ChatApprovalRoutes
    {
        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly string? _ApiKey;
        private readonly CloudRoutePolicy _Policy;
        private readonly RunRegistry _Runs;

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        /// <param name="policy">Mux Cloud remote-approval policy.</param>
        /// <param name="runs">The run registry holding the pending approvals and questions.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="policy"/> or <paramref name="runs"/> is null.</exception>
        internal ChatApprovalRoutes(string? apiKey, CloudRoutePolicy policy, RunRegistry runs)
        {
            _ApiKey = apiKey;
            _Policy = policy ?? throw new ArgumentNullException(nameof(policy));
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
        }

        /// <summary>
        /// Register the capabilities, answer, and approve routes, in that order.
        /// </summary>
        /// <param name="app">Watson webserver.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="app"/> is null.</exception>
        internal void Register(Webserver app)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));

            // What this caller may do about tool approvals: lets the dashboard enable or disable its auto-approve
            // switch. The run itself enforces the same rule, so this is informational only.
            app.Get("/v3.0/api/chat/capabilities", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return (object)new ApiError("Unauthorized", "Authentication required.");
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(Capabilities(RelayContext.IsRelayed(req.Http))).ConfigureAwait(false);
            }, Documentation.ChatApiDoc.CapabilitiesGet);

            // Answer an ask_user question raised during a streamed run. ask_user has no side effects of its own (the
            // model only receives the answer), so it is answerable through the relay even when remote tool approval
            // is off.
            app.Post("/v3.0/api/chat/answer", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey))
                {
                    return (object)new ApiError("Unauthorized", "Authentication required.");
                }

                ChatAnswerRequest? answer;
                try
                {
                    answer = JsonSerializer.Deserialize<ChatAnswerRequest>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions);
                }
                catch (Exception)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (answer == null || string.IsNullOrWhiteSpace(answer.RunId) || string.IsNullOrWhiteSpace(answer.QuestionId))
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "'runId' and 'questionId' are required.");
                }

                if (_Runs.TryGet(answer.RunId, out RunHandle? handle) && handle != null
                    && handle.ResolveQuestion(answer.QuestionId, ChatEventMapper.ToResponse(answer.Answers, answer.Other, answer.Skip)))
                {
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new { ok = true }).ConfigureAwait(false);
                }

                req.Http.Response.StatusCode = 404;
                return (object)new ApiError("NotFound", "No pending question for that run and question id.");
            }, Documentation.ChatApiDoc.Answer);

            // Answer an approval prompt raised during an interactive web chat run. The streaming run is
            // blocked awaiting this decision; resolving the pending completion source unblocks it.
            app.Post("/v3.0/api/chat/approve", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey))
                {
                    return (object)new ApiError("Unauthorized", "Authentication required.");
                }

                if (!_Policy.AllowsApprovalDecision(RelayContext.IsRelayed(req.Http)))
                {
                    req.Http.Response.StatusCode = 403;
                    return (object)new ApiError("Forbidden", "This machine does not accept tool approvals through Mux Cloud (cloud.allowRemoteToolApproval is false).");
                }

                ChatApproveRequest? decision;
                try
                {
                    decision = JsonSerializer.Deserialize<ChatApproveRequest>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions);
                }
                catch (Exception)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (decision == null || string.IsNullOrWhiteSpace(decision.RunId) || string.IsNullOrWhiteSpace(decision.ToolCallId))
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "'runId' and 'toolCallId' are required.");
                }

                string verdict = (decision.Decision ?? "n").Trim().ToLowerInvariant();
                if (verdict != "y" && verdict != "always")
                {
                    verdict = "n";
                }

                if (_Runs.TryGet(decision.RunId, out RunHandle? handle) && handle != null
                    && handle.ResolveApproval(decision.ToolCallId, verdict))
                {
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new { ok = true }).ConfigureAwait(false);
                }

                req.Http.Response.StatusCode = 404;
                return (object)new ApiError("NotFound", "No pending approval for that run and tool call.");
            }, Documentation.ChatApiDoc.Approve);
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
    }
}
