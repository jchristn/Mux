namespace Mux.Server.Routes
{
    using System;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Checkpoints;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver;
    using WatsonWebserver.Core;

    /// <summary>
    /// <c>POST /v3.0/api/sessions/{id}/retry</c>: the server half of <c>/retry</c> for the dashboard, VS Code, and Mux
    /// Cloud. It cuts the last turn off the saved conversation, restores that turn's files inside a git work tree,
    /// tells viewers (<c>session_rewound</c>), and returns the prompt for the caller to run through the chat stream.
    /// </summary>
    public sealed class SessionRetryRoutes
    {
        #region Private-Members

        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        private readonly SessionStore _SessionStore;
        private readonly RunRegistry _Runs;
        private readonly CheckpointRegistry _Checkpoints;

        #endregion

        #region Constructors-and-Factories

        /// <summary>Instantiate.</summary>
        /// <param name="sessionStore">The shared session store.</param>
        /// <param name="runs">The run registry, to refuse a retry while a run is in flight and to notify viewers.</param>
        /// <param name="checkpoints">The per-directory checkpoint registry the chat stream records into.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        public SessionRetryRoutes(SessionStore sessionStore, RunRegistry runs, CheckpointRegistry checkpoints)
        {
            _SessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
            _Checkpoints = checkpoints ?? throw new ArgumentNullException(nameof(checkpoints));
        }

        #endregion

        #region Public-Methods

        /// <summary>Register routes.</summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="routes"/> is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Post("/v3.0/api/sessions/{id}/retry", async (req) => await RetryAsync(req.Http, req.Parameters?["id"] ?? string.Empty).ConfigureAwait(false), Documentation.SessionsApiDoc.SessionRetry);
        }

        #endregion

        #region Private-Methods

        private async Task<object> RetryAsync(HttpContextBase ctx, string id)
        {
            SessionRetryRequest body = new SessionRetryRequest();
            string raw = ctx.Request.DataAsString ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try
                {
                    body = JsonSerializer.Deserialize<SessionRetryRequest>(raw, _JsonOptions) ?? new SessionRetryRequest();
                }
                catch (JsonException)
                {
                    ctx.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "Request body is not valid JSON.");
                }
            }

            SessionSnapshot? snapshot = await _SessionStore.LoadAsync(id, ctx.Token).ConfigureAwait(false);
            if (snapshot == null)
            {
                ctx.Response.StatusCode = 404;
                return new ApiError("NotFound", "No session has the id '" + id + "'.");
            }

            if (_Runs.FindBySession(id).Any(r => !r.IsTerminal))
            {
                ctx.Response.StatusCode = 409;
                return new ApiError("Conflict", "A run is in progress for this conversation. Stop it or wait for it to finish, then retry.");
            }

            CheckpointManager? files = string.IsNullOrWhiteSpace(snapshot.WorkingDirectory)
                ? null
                : await _Checkpoints.GetOrCreateAsync(snapshot.WorkingDirectory, ctx.Token).ConfigureAwait(false);
            TurnRetryPlan plan;
            try
            {
                plan = await new TurnRetryService(files).PrepareAsync(
                    snapshot.ConversationHistory,
                    new TurnRetryRequest { EditedPrompt = body.Prompt, RestoreFiles = body.RestoreFiles ?? true },
                    ctx.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                ctx.Response.StatusCode = 500;
                return new ApiError("RetryFailed", "Restoring the files failed: " + ex.Message);
            }

            if (!plan.CanRetry)
            {
                ctx.Response.StatusCode = 409;
                return new ApiError("Conflict", "This conversation has no turn to retry.");
            }

            int before = snapshot.ConversationHistory.Count;
            await new SessionService(_SessionStore).RewindConversationAsync(id, plan.Conversation, CancellationToken.None).ConfigureAwait(false);
            _Runs.NotifySessionRewound(new SessionRewoundNotice { SessionId = id, MessageCount = plan.Conversation.Count, RemovedCount = plan.Removed.Count, FilesRestored = plan.FilesRestored });

            ctx.Response.StatusCode = 200;
            return new SessionRetryResult
            {
                SessionId = id,
                Prompt = plan.Prompt,
                OriginalPrompt = plan.OriginalPrompt,
                MessagesBefore = before,
                MessagesAfter = plan.Conversation.Count,
                RemovedCount = plan.Removed.Count,
                IsRepository = plan.FilesAvailable,
                FilesRestored = plan.FilesRestored,
                FilesSkipped = plan.FilesSkipped,
                Messages = ChatMessageMapper.ToDtoList(plan.Conversation)
            };
        }

        #endregion
    }
}
