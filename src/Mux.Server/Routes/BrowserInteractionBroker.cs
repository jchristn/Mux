namespace Mux.Server.Routes
{
    using System;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Interaction;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Carries a streamed run's interactive prompts to the client: tool approvals and <c>ask_user</c> questions are
    /// sent over the run's Server-Sent Events stream and registered on the <see cref="RunHandle"/>, so either the
    /// REST routes (<c>POST /v3.0/api/chat/approve</c>, <c>POST /v3.0/api/chat/answer</c>) or a WebSocket frame can
    /// resolve them. Stateless and thread-safe; all pending state lives on the run handle.
    /// </summary>
    internal static class BrowserInteractionBroker
    {
        /// <summary>How long a run waits for an answer to an <c>ask_user</c> question before continuing without one.</summary>
        internal const int AskUserTimeoutSeconds = 900;

        /// <summary>
        /// Streams an approval prompt to the browser and blocks the run until the browser answers, the run is
        /// canceled, or the client disconnects. Only used when interactive approval is allowed for the caller.
        /// </summary>
        /// <param name="ctx">The streaming request context.</param>
        /// <param name="handle">The run handle the pending approval is registered on.</param>
        /// <param name="toolCall">The proposed tool call; a call without an id is denied.</param>
        /// <param name="seconds">The client-side auto-approve countdown, in seconds, shown with the prompt.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns><c>y</c> or <c>always</c> to approve, <c>n</c> to deny (also on send failure, cancellation, or
        /// disconnect).</returns>
        internal static async Task<string> RequestApprovalAsync(HttpContextBase ctx, RunHandle handle, ToolCall toolCall, int seconds, CancellationToken cancellationToken)
        {
            string toolCallId = toolCall?.Id ?? string.Empty;
            if (string.IsNullOrEmpty(toolCallId))
            {
                return "n";
            }

            TaskCompletionSource<string> source = handle.RegisterApproval(toolCallId, toolCall?.Name ?? string.Empty, toolCall?.Arguments ?? string.Empty, seconds);

            try
            {
                await ctx.Response.SendEvent(new ServerSentEvent
                {
                    Event = "approval",
                    Data = JsonSerializer.Serialize(new ChatApprovalRequest
                    {
                        RunId = handle.RunId,
                        ToolCallId = toolCallId,
                        Name = toolCall?.Name ?? string.Empty,
                        Arguments = toolCall?.Arguments ?? string.Empty,
                        ToolAutoApproveSeconds = seconds
                    })
                }, false, ctx.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                handle.ResolveApproval(toolCallId, "n");
                return "n";
            }

            try
            {
                // The visible client owns the countdown and posts its normal approval decision.
                // Disconnecting or cancelling a run must never leave a server-side auto-approval timer.
                using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(handle.Token, ctx.Token, cancellationToken);
                return await source.Task.WaitAsync(stop.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Fall through to deny on cancellation/disconnect.
            }

            handle.ResolveApproval(toolCallId, "n");
            return "n";
        }

        /// <summary>
        /// Streams an <c>ask_user</c> question to the client and waits for its answer, a skip, the run ending, or
        /// the <see cref="AskUserTimeoutSeconds"/> timeout. A timeout surfaces to the model as an unanswered
        /// question so it picks a sensible default and continues.
        /// </summary>
        /// <param name="ctx">The streaming request context.</param>
        /// <param name="handle">The run handle the pending question is registered on.</param>
        /// <param name="question">The question.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>The client's answer.</returns>
        /// <exception cref="TimeoutException">Thrown when no answer arrives before the timeout.</exception>
        /// <exception cref="OperationCanceledException">Thrown when the run or the wait is canceled.</exception>
        internal static async Task<AskUserResponse> RequestAnswerAsync(HttpContextBase ctx, RunHandle handle, AskUserRequest question, CancellationToken cancellationToken)
        {
            string questionId = "q_" + Guid.NewGuid().ToString("N");
            TaskCompletionSource<AskUserResponse> source = handle.RegisterQuestion(questionId, question, AskUserTimeoutSeconds);

            ChatAskUserEvent payload = new ChatAskUserEvent
            {
                RunId = handle.RunId,
                QuestionId = questionId,
                Question = question.Question,
                MultiSelect = question.MultiSelect,
                TimeoutSeconds = AskUserTimeoutSeconds
            };

            foreach (AskUserOption option in question.Options)
            {
                payload.Options.Add(new ChatAskUserOptionDto { Label = option.Label, Description = option.Description });
            }

            try
            {
                await ctx.Response.SendEvent(new ServerSentEvent { Event = "ask_user", Data = JsonSerializer.Serialize(payload) }, false, ctx.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The stream may be gone; a WebSocket subscriber can still answer until the timeout.
            }

            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(handle.Token, cancellationToken);
            try
            {
                return await source.Task.WaitAsync(TimeSpan.FromSeconds(AskUserTimeoutSeconds), stop.Token).ConfigureAwait(false);
            }
            finally
            {
                handle.ResolveQuestion(questionId, null);
            }
        }
    }
}
