namespace Mux.Server.Routes
{
    using System;
    using System.Threading.Tasks;
    using Mux.Core.Jobs;
    using Mux.Core.Runs;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// <c>POST /v3.0/api/runs/{runId}/steer</c>: sends a message into a running turn. It is added to the conversation
    /// as a user message before the run's next model call, never during a tool call, and a <c>run_steered</c> event
    /// reports the delivery. A finished run, or a run mirrored from another process, answers 409 so the client
    /// sends the text as a new prompt instead. Steering adds only words to a run's context, so like answering a
    /// question it is allowed through Mux Cloud whatever <c>cloud.allowRemoteToolApproval</c> says.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    internal sealed class RunSteerRoutes
    {
        #region Private-Members

        private readonly RunRegistry _Runs;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="runs">The run registry.</param>
        /// <exception cref="ArgumentNullException"><paramref name="runs"/> is null.</exception>
        internal RunSteerRoutes(RunRegistry runs)
        {
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Register the route.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException"><paramref name="routes"/> is null.</exception>
        internal void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.POST, "/v3.0/api/runs/{runId}/steer", RouteOperationEnum.Execute, Documentation.ChatApiDoc.Steer, SteerAsync);
        }

        /// <summary>
        /// Posts <paramref name="text"/> to the run, applying the route's rules. Shared by the REST route and the
        /// WebSocket <c>steer</c> action.
        /// </summary>
        /// <param name="runId">The run id.</param>
        /// <param name="text">The message.</param>
        /// <param name="source">Where the message came from: <c>rest</c> or <c>websocket</c>.</param>
        /// <returns>The accepted message.</returns>
        /// <exception cref="InvalidInputException">The text is missing, blank, or too long.</exception>
        /// <exception cref="ResourceNotFoundException">No run has that id.</exception>
        /// <exception cref="ConflictException">The run has ended (<c>RunFinished</c>), is mirrored from another process (<c>RunNotSteerable</c>), or already holds the most waiting messages (<c>SteeringFull</c>).</exception>
        internal RunSteerReply Post(string runId, string? text, string source)
        {
            // An unknown run answers 404 whatever the body says, like every route with a path id.
            if (!_Runs.TryGet(runId, out RunHandle? handle) || handle == null) throw new ResourceNotFoundException("No run with id " + runId + ".");
            string trimmed = (text ?? string.Empty).Trim();
            if (trimmed.Length == 0) throw new InvalidInputException("The steering text is required.") { Field = "text", DetailCode = "Required" };
            if (trimmed.Length > SteeringInbox.MaxMessageLength) throw new InvalidInputException("The steering text is longer than " + SteeringInbox.MaxMessageLength + " characters.") { Field = "text", DetailCode = "TooLong" };

            SteeringInbox? inbox = handle.Steering;
            if (inbox == null && !handle.IsTerminal)
            {
                throw new ConflictException(ErrorCodes.Conflict, "Run " + runId + " runs in another process (a terminal or desktop run mirrored here) and cannot be steered from this server.") { DetailCode = "RunNotSteerable" };
            }

            if (inbox == null || handle.IsTerminal)
            {
                throw new ConflictException(ErrorCodes.Conflict, "Run " + runId + " has finished. Send the text as a new prompt.") { DetailCode = "RunFinished" };
            }

            SteeringPostResultEnum result = inbox.TryPost(trimmed, source, out SteeringMessage? message);
            if (result == SteeringPostResultEnum.Closed)
            {
                throw new ConflictException(ErrorCodes.Conflict, "Run " + runId + " has finished. Send the text as a new prompt.") { DetailCode = "RunFinished" };
            }

            if (result == SteeringPostResultEnum.Full || message == null)
            {
                throw new ConflictException(ErrorCodes.Conflict, "Run " + runId + " already has " + SteeringInbox.MaxPending + " steering messages waiting.") { DetailCode = "SteeringFull" };
            }

            return new RunSteerReply { RunId = runId, SteeringId = message.Id, Text = message.Text, Pending = inbox.PendingCount, ReceivedUtc = message.ReceivedUtc };
        }

        #endregion

        #region Private-Methods

        private Task SteerAsync(HttpContextBase ctx)
        {
            string runId = Api.Path(ctx, "runId");
            RunSteerRequest request = Api.ReadJson<RunSteerRequest>(ctx);
            RunSteerReply reply = Post(runId, request.Text, "rest");
            return Api.SendJsonAsync(ctx, 202, reply);
        }

        #endregion
    }
}
