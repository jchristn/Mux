namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Rendering;
    using Mux.Core.Agent;
    using Mux.Core.Approvals;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Processes;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Core.Tools;
    using Mux.Core.Utility;
    using Mux.Localization;

    /// <summary>
    /// Finds, names, and saves the session a <c>mux print</c> run continues. Stateless and thread safe.
    /// </summary>
    internal static class PrintSessionResolver
    {
        /// <summary>
        /// Resolves the source session snapshot for a resume/continue/session-id/fork request. Returns null
        /// when a specific <c>--session-id</c> does not yet exist (a fresh session is created under it).
        /// </summary>
        /// <param name="store">The session store. Must not be null.</param>
        /// <param name="settings">The parsed print settings. Must not be null.</param>
        /// <param name="cancellationToken">A token to observe for cancellation.</param>
        /// <returns>The resolved snapshot, or null when starting a fresh session under an explicit id.</returns>
        /// <exception cref="InvalidOperationException">Thrown when a requested session cannot be found.</exception>
        internal static async Task<SessionSnapshot?> ResolveSessionSnapshotAsync(
            SessionStore store,
            PrintSettings settings,
            CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(settings.Resume))
            {
                string key = settings.Resume!.Trim();
                SessionSnapshot? byId = await TryLoadByIdAsync(store, key, cancellationToken).ConfigureAwait(false);
                if (byId != null)
                {
                    return byId;
                }

                SessionSnapshot? byTitle = await FindByTitleAsync(store, key, cancellationToken).ConfigureAwait(false);
                if (byTitle != null)
                {
                    return byTitle;
                }

                throw new InvalidOperationException($"No session found matching id or title '{key}'.");
            }

            if (settings.Continue)
            {
                SessionSnapshot? mostRecent = await FindMostRecentAsync(store, cancellationToken).ConfigureAwait(false);
                if (mostRecent == null)
                {
                    throw new InvalidOperationException("No sessions to continue in the active config directory.");
                }

                return mostRecent;
            }

            if (!string.IsNullOrWhiteSpace(settings.SessionId))
            {
                return await TryLoadByIdAsync(store, settings.SessionId!.Trim(), cancellationToken).ConfigureAwait(false);
            }

            throw new InvalidOperationException(
                "--fork-session requires --resume, --continue, or --session-id to identify the source session.");
        }

        /// <summary>
        /// Computes the session id the run persists under, honoring forking and explicit ids.
        /// </summary>
        /// <param name="settings">The parsed print settings. Must not be null.</param>
        /// <param name="loaded">The resolved source snapshot, or null.</param>
        /// <returns>The effective session id.</returns>
        internal static string ResolveEffectiveSessionId(PrintSettings settings, SessionSnapshot? loaded)
        {
            if (settings.ForkSession)
            {
                return Guid.NewGuid().ToString("N");
            }

            if (loaded != null)
            {
                return loaded.Id;
            }

            if (!string.IsNullOrWhiteSpace(settings.SessionId))
            {
                return settings.SessionId!.Trim();
            }

            return Guid.NewGuid().ToString("N");
        }

        internal static async Task<SessionSnapshot?> TryLoadByIdAsync(SessionStore store, string id, CancellationToken cancellationToken)
        {
            try
            {
                return await store.LoadAsync(id, cancellationToken).ConfigureAwait(false);
            }
            catch (ArgumentException)
            {
                // The key is not a valid on-disk id (e.g. a title with spaces); fall back to a title search.
                return null;
            }
        }

        internal static async Task<SessionSnapshot?> FindByTitleAsync(SessionStore store, string title, CancellationToken cancellationToken)
        {
            IReadOnlyList<SessionSnapshot> all = await store.ListAsync(cancellationToken).ConfigureAwait(false);
            return all
                .Where((SessionSnapshot s) => string.Equals(s.Title, title, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending((SessionSnapshot s) => s.UpdatedUtc)
                .FirstOrDefault();
        }

        internal static async Task<SessionSnapshot?> FindMostRecentAsync(SessionStore store, CancellationToken cancellationToken)
        {
            IReadOnlyList<SessionSnapshot> all = await store.ListAsync(cancellationToken).ConfigureAwait(false);
            return all
                .OrderByDescending((SessionSnapshot s) => s.UpdatedUtc)
                .FirstOrDefault();
        }

        internal static async Task PersistSessionAsync(
            SessionStore store,
            string sessionId,
            SessionSnapshot? source,
            ResolvedRuntime runtime,
            string prompt,
            IReadOnlyList<ConversationMessage> finalConversation,
            IReadOnlyList<string> launchLabels,
            IReadOnlyList<string> launchTags,
            CancellationToken cancellationToken)
        {
            DateTime nowUtc = DateTime.UtcNow;

            List<ConversationMessage> history = finalConversation
                .Where((ConversationMessage m) => m.Role != RoleEnum.System)
                .ToList();

            List<string> promptHistory = source?.PromptHistory != null
                ? new List<string>(source.PromptHistory)
                : new List<string>();
            promptHistory.Add(prompt);

            SessionSnapshot snapshot = new SessionSnapshot
            {
                Id = sessionId,
                Title = !string.IsNullOrWhiteSpace(source?.Title)
                    ? source!.Title
                    : SessionTitleHelper.Normalize(prompt),
                EndpointName = runtime.Endpoint.Name,
                Model = runtime.Endpoint.Model,
                ConversationHistory = history,
                PromptHistory = promptHistory,
                CreatedUtc = source?.CreatedUtc ?? nowUtc,
                UpdatedUtc = nowUtc
            };

            // Preserve labels/tags from a resumed session, then apply any supplied at launch (--label/--tag),
            // normalized through the shared rules so a headless run annotates identically to every surface.
            if (source != null)
            {
                snapshot.Labels = new List<string>(source.Labels);
                foreach (SessionTag tag in source.Tags) snapshot.Tags.Add(new SessionTag(tag.Key, tag.Value));
            }

            foreach (string raw in launchLabels)
            {
                if (SessionMetadataNormalizer.TryNormalizeLabel(raw, out string label, out _)
                    && !snapshot.Labels.Exists(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)))
                {
                    snapshot.Labels.Add(label);
                }
            }

            foreach (string raw in launchTags)
            {
                if (SessionMetadataNormalizer.TryParseTag(raw, out SessionTag? tag, out _) && tag != null)
                {
                    SessionTag? existing = snapshot.Tags.Find(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase));
                    if (existing != null) existing.Value = tag.Value;
                    else snapshot.Tags.Add(tag);
                }
            }

            await store.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }
    }
}
