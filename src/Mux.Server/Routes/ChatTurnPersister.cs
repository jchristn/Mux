namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Server.Models;

    /// <summary>
    /// Persists a completed web-chat turn into the shared session store, signals viewers to reload the transcript,
    /// and replaces the first-prompt title with a generated summary once a conversation is long enough. Every
    /// operation is best-effort and non-cancellable: the browser may already have disconnected when the run
    /// finished, but the turn must still be saved. Thread-safe.
    /// </summary>
    internal sealed class ChatTurnPersister
    {
        private readonly SessionStore? _SessionStore;
        private readonly RunRegistry _Runs;

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="sessionStore">The shared session store; null disables persistence.</param>
        /// <param name="runs">The run registry used to raise <c>transcript_changed</c>.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="runs"/> is null.</exception>
        internal ChatTurnPersister(SessionStore? sessionStore, RunRegistry runs)
        {
            _SessionStore = sessionStore;
            _Runs = runs ?? throw new ArgumentNullException(nameof(runs));
        }

        /// <summary>
        /// Persists a completed turn. Loads the existing snapshot first so prior turns' full-fidelity history
        /// (including tool calls) is preserved, then appends the turn: the user prompt, every assistant message with
        /// its tool calls, the tool results, and the final reply (or, without the loop's conversation, the prompt and
        /// reply alone). Never throws.
        /// </summary>
        /// <param name="sessionId">The session id; blank skips persistence.</param>
        /// <param name="endpoint">The endpoint the turn ran on.</param>
        /// <param name="workingDirectory">The run's working directory, recorded on the session when not blank.</param>
        /// <param name="priorFromRequest">The prior messages from the request, used only for a brand-new session.</param>
        /// <param name="prompt">The user prompt as sent to the model.</param>
        /// <param name="assistantText">The assistant reply.</param>
        /// <param name="assistantThinking">The assistant reasoning, or empty.</param>
        /// <param name="stats">The turn's timing and token statistics.</param>
        /// <param name="completedConversation">The agent loop's final conversation: the turn's messages are taken from it (the whole history for native xAI sessions).</param>
        /// <param name="steered">The steering messages the turn delivered, inserted after the prompt when the turn is saved as prompt and answer. Null inserts none.</param>
        /// <returns>A task that completes when the turn is saved (or skipped).</returns>
        internal async Task PersistTurnAsync(
            string sessionId,
            EndpointConfig endpoint,
            string workingDirectory,
            List<ConversationMessage> priorFromRequest,
            string prompt,
            string assistantText,
            string assistantThinking,
            ChatStats stats,
            IReadOnlyList<ConversationMessage>? completedConversation = null,
            IReadOnlyList<RunSteeredEvent>? steered = null)
        {
            if (_SessionStore == null || string.IsNullOrWhiteSpace(sessionId))
            {
                return;
            }

            try
            {
                SessionSnapshot? existing = await _SessionStore.LoadAsync(sessionId, CancellationToken.None).ConfigureAwait(false);
                DateTime now = DateTime.UtcNow;
                SessionSnapshot snapshot = existing ?? new SessionSnapshot { Id = sessionId, CreatedUtc = now };
                snapshot.Id = sessionId;
                int charsBefore = SessionTitleGenerator.ConversationCharCount(existing?.ConversationHistory ?? priorFromRequest);

                // Prefer the stored history (preserves tool-call structure from prior turns); fall back to the
                // request's prior messages only for a brand-new session.
                List<ConversationMessage> prior = existing != null && existing.ConversationHistory.Count > 0
                    ? existing.ConversationHistory
                    : priorFromRequest;

                List<ConversationMessage> updated = new List<ConversationMessage>(prior)
                {
                    new ConversationMessage { Role = RoleEnum.User, Content = prompt },
                    new ConversationMessage
                    {
                        Role = RoleEnum.Assistant,
                        Content = assistantText,
                        Reasoning = string.IsNullOrEmpty(assistantThinking) ? null : assistantThinking,
                        Telemetry = new MessageTelemetry
                        {
                            Model = endpoint.Model,
                            TtftMs = stats.TtftMs, StreamingMs = stats.StreamingMs, TotalMs = stats.TotalMs,
                            InputTokens = stats.InputTokens, OutputTokens = stats.OutputTokens, TotalTokens = stats.TotalTokens
                        }
                    }
                };

                // Steering the turn delivered sits between the prompt and the answer, marked as steering. The paths below
                // that keep the run's own messages already carry it.
                SteeringDelivery.InsertAfterPrompt(updated, prior.Count, steered);

                if (endpoint.AdapterType == AdapterTypeEnum.XAi && completedConversation != null && completedConversation.Count > 0)
                {
                    // A single display reply cannot represent Responses function outputs or encrypted state.
                    MessageTelemetry? telemetry = updated[updated.Count - 1].Telemetry;
                    updated = completedConversation.Where(m => m.Role != RoleEnum.System || m.DisplayOnly).ToList();
                    ConversationMessage? finalAssistant = updated.LastOrDefault(m => m.Role == RoleEnum.Assistant);
                    if (finalAssistant != null)
                    {
                        finalAssistant.Telemetry = telemetry;
                        finalAssistant.Reasoning = string.IsNullOrEmpty(assistantThinking) ? null : assistantThinking;
                    }
                }
                else if (completedConversation != null)
                {
                    // Keep the turn's tool calls and tool results, so a resumed conversation shows its tool cards.
                    List<ConversationMessage>? turn = TurnMessages(completedConversation, prompt);
                    if (turn != null)
                    {
                        ConversationMessage reply = updated[updated.Count - 1];
                        ConversationMessage last = turn[turn.Count - 1];
                        if (last.Role == RoleEnum.Assistant)
                        {
                            last.Telemetry = reply.Telemetry;
                            if (!string.IsNullOrEmpty(assistantThinking)) last.Reasoning = assistantThinking;
                        }
                        else
                        {
                            turn.Add(reply);
                        }

                        updated = new List<ConversationMessage>(prior);
                        updated.AddRange(turn);
                    }
                }

                snapshot.ConversationHistory = updated;
                snapshot.EndpointName = endpoint.Name;
                snapshot.Model = endpoint.Model;
                snapshot.UpdatedUtc = now;
                if (!string.IsNullOrWhiteSpace(workingDirectory))
                {
                    snapshot.WorkingDirectory = workingDirectory;
                }

                if (!snapshot.TitlePinned && string.IsNullOrWhiteSpace(snapshot.Title))
                {
                    snapshot.Title = SessionTitleHelper.Normalize(prompt, SessionTitleHelper.DefaultTitle);
                }

                // Persist through the shared service so the web/editor path uses the same anti-truncation
                // reconcile and field-preservation as the terminal and desktop apps.
                await new SessionService(_SessionStore).PersistConversationAsync(snapshot, CancellationToken.None).ConfigureAwait(false);

                // Tell every surface viewing this session to reload the transcript. The run's own
                // run_completed already reaches same-hub run subscribers, but transcript_changed is the
                // uniform signal that also reaches viewers attached only session-scoped, and it fires for the
                // upsert path too.
                _Runs.NotifyTranscriptChanged(sessionId);

                // Once the conversation crosses the summary threshold, replace the first-prompt title with an AI
                // summary of the whole conversation, the way the desktop does. Runs in the background so the reply
                // is not held up; viewers reload on the transcript signal it raises.
                if (!snapshot.TitlePinned && SessionTitleGenerator.CrossesThreshold(charsBefore, SessionTitleGenerator.ConversationCharCount(snapshot.ConversationHistory)))
                {
                    List<ConversationMessage> titleHistory = new List<ConversationMessage>(snapshot.ConversationHistory);
                    _ = Task.Run(() => ApplyGeneratedTitleAsync(sessionId, endpoint, titleHistory, CancellationToken.None));
                }
            }
            catch (Exception)
            {
                // Best-effort persistence.
            }
        }

        // The messages the loop added for this turn: from the last user message carrying the prompt to the end, without
        // system messages the model alone sees. Null when the prompt is not in the conversation.
        private static List<ConversationMessage>? TurnMessages(IReadOnlyList<ConversationMessage> conversation, string prompt)
        {
            for (int i = conversation.Count - 1; i >= 0; i--)
            {
                ConversationMessage message = conversation[i];
                if (message.Role != RoleEnum.User || message.Steering || !string.Equals(message.Content, prompt, StringComparison.Ordinal)) continue;
                List<ConversationMessage> turn = new List<ConversationMessage>();
                for (int j = i; j < conversation.Count; j++)
                {
                    if (conversation[j].Role != RoleEnum.System || conversation[j].DisplayOnly) turn.Add(conversation[j]);
                }

                return turn;
            }

            return null;
        }

        // Generates an AI title for a session and saves it unless a title was pinned meanwhile. Best-effort.
        private async Task ApplyGeneratedTitleAsync(string sessionId, EndpointConfig endpoint, List<ConversationMessage> history, CancellationToken token)
        {
            if (_SessionStore == null)
            {
                return;
            }

            try
            {
                bool ignoreCert = false;
                MuxSettings? settings = null;
                try { settings = SettingsLoader.LoadSettings(); ignoreCert = settings.IgnoreCertErrors; } catch (Exception) { }

                EndpointConfig titleEndpoint = Mux.Core.Endpoints.Routing.RoutingRuntime.ResolveSideCall(settings, Mux.Core.Endpoints.Routing.RoutingCallKinds.Title, endpoint);
                string? title = await SessionTitleGenerator.GenerateAsync(titleEndpoint, history, ignoreCert, token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(title))
                {
                    return;
                }

                SessionSnapshot? current = await _SessionStore.LoadAsync(sessionId, token).ConfigureAwait(false);
                if (current == null || current.TitlePinned)
                {
                    return;
                }

                current.Title = title!;
                await _SessionStore.SaveAsync(current, token).ConfigureAwait(false);
                _Runs.NotifyTranscriptChanged(sessionId);
            }
            catch (Exception)
            {
                // A title is cosmetic; failures keep the first-prompt title.
            }
        }
    }
}
