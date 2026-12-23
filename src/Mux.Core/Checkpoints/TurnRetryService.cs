namespace Mux.Core.Checkpoints
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;

    /// <summary>
    /// Prepares <c>/retry</c> the same way on every surface: find the last turn, cut it off the conversation, restore
    /// the files it changed (inside a git work tree), and choose the prompt to run again. Starting the new turn and
    /// persisting the conversation stay with the caller, which owns both.
    /// <para>Thread safety: no state of its own; file restores serialize on the <see cref="CheckpointManager"/>.</para>
    /// </summary>
    public sealed class TurnRetryService
    {
        #region Private-Members

        private readonly CheckpointManager? _Files;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TurnRetryService"/> class.
        /// </summary>
        /// <param name="files">The checkpoint manager for the working directory, or null outside a git work tree (then a
        /// retry rewinds the conversation only).</param>
        public TurnRetryService(CheckpointManager? files)
        {
            _Files = files;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Works out the retry and restores the files. The conversation passed in is not modified.
        /// </summary>
        /// <param name="conversation">The conversation as it is now. Required.</param>
        /// <param name="request">The retry request. Required.</param>
        /// <param name="cancellationToken">A token to cancel the file restore.</param>
        /// <returns>The plan; <see cref="TurnRetryPlan.CanRetry"/> is false when there is no turn to retry.</returns>
        /// <exception cref="ArgumentNullException">A required argument is null.</exception>
        public async Task<TurnRetryPlan> PrepareAsync(IReadOnlyList<ConversationMessage> conversation, TurnRetryRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(conversation);
            ArgumentNullException.ThrowIfNull(request);

            TurnRetryPlan plan = new TurnRetryPlan { FilesAvailable = _Files != null };
            int keep;
            string original;
            TurnMarker? marker = request.LastTurn;
            if (marker != null && MarkerFits(conversation, marker))
            {
                keep = marker.ConversationLength;
                original = marker.Prompt;
            }
            else
            {
                keep = ConversationRewind.FindLastTurnStart(conversation);
                original = keep >= 0 ? conversation[keep].Content ?? string.Empty : string.Empty;
            }

            string edited = (request.EditedPrompt ?? string.Empty).Trim();
            string prompt = edited.Length > 0 ? edited : original;
            plan.OriginalPrompt = original;
            if (keep < 0 || prompt.Trim().Length == 0)
            {
                plan.Conversation = new List<ConversationMessage>(conversation);
                return plan;
            }

            ConversationCut cut = ConversationRewind.Cut(conversation, keep);
            plan.CanRetry = true;
            plan.Prompt = prompt;
            plan.Conversation = cut.Kept;
            plan.Removed = cut.Removed;

            if (_Files != null && request.RestoreFiles)
            {
                Checkpoint? next = _Files.NextUndo;
                if (next != null && next.ConversationLength != Checkpoint.UnknownConversationLength && next.ConversationLength != keep)
                {
                    plan.FilesSkipped = true;
                }
                else if (next != null)
                {
                    Checkpoint? restored = await _Files.UndoAsync(cancellationToken).ConfigureAwait(false);
                    plan.FilesRestored = restored != null;
                    plan.RestoredLabel = restored?.Label;
                }
            }

            return plan;
        }

        #endregion

        #region Private-Methods

        // A marker still describes this conversation when its length fits, no later turn starts after it, and the message at
        // that point (if any) is the start of a turn. A reload from another surface can leave it stale; then the conversation
        // itself decides.
        private static bool MarkerFits(IReadOnlyList<ConversationMessage> conversation, TurnMarker marker)
        {
            if (marker.Prompt.Trim().Length == 0 || marker.ConversationLength > conversation.Count) return false;
            if (ConversationRewind.FindLastTurnStart(conversation) > marker.ConversationLength) return false;
            if (marker.ConversationLength == conversation.Count) return true;
            return ConversationRewind.IsTurnStart(conversation[marker.ConversationLength]);
        }

        #endregion
    }
}
