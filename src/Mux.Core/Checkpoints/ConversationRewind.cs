namespace Mux.Core.Checkpoints
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// The conversation half of a rewind: where the last turn starts, and cutting a conversation back to a length.
    /// A turn starts at a user message the person typed: a user message with no <see cref="ConversationMessage.Origin"/>
    /// (verify and stop-hook hand-backs and steering are inside a turn) that is not display-only.
    /// <para>Thread safety: stateless; safe to call concurrently. Inputs are never modified.</para>
    /// </summary>
    public static class ConversationRewind
    {
        #region Public-Methods

        /// <summary>
        /// The index of the user message that starts the last turn, or -1 when the conversation has none.
        /// </summary>
        /// <param name="conversation">The conversation. Required.</param>
        /// <returns>The index, or -1.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="conversation"/> is null.</exception>
        public static int FindLastTurnStart(IReadOnlyList<ConversationMessage> conversation)
        {
            ArgumentNullException.ThrowIfNull(conversation);
            for (int i = conversation.Count - 1; i >= 0; i--)
            {
                if (IsTurnStart(conversation[i])) return i;
            }

            return -1;
        }

        /// <summary>
        /// True when the message starts a turn: a user message the person typed.
        /// </summary>
        /// <param name="message">The message, or null (false).</param>
        /// <returns>True for a turn-start user message.</returns>
        public static bool IsTurnStart(ConversationMessage? message)
        {
            return message != null
                && message.Role == RoleEnum.User
                && !message.DisplayOnly
                && string.IsNullOrEmpty(message.Origin);
        }

        /// <summary>
        /// Splits a conversation at a length: the messages kept and the messages cut.
        /// </summary>
        /// <param name="conversation">The conversation. Required.</param>
        /// <param name="keepCount">How many leading messages to keep; clamped to 0 through the conversation length.</param>
        /// <returns>The kept and cut messages, as new lists.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="conversation"/> is null.</exception>
        public static ConversationCut Cut(IReadOnlyList<ConversationMessage> conversation, int keepCount)
        {
            ArgumentNullException.ThrowIfNull(conversation);
            int keep = Math.Clamp(keepCount, 0, conversation.Count);
            List<ConversationMessage> kept = new List<ConversationMessage>(keep);
            List<ConversationMessage> removed = new List<ConversationMessage>(conversation.Count - keep);
            for (int i = 0; i < conversation.Count; i++)
            {
                if (i < keep) kept.Add(conversation[i]);
                else removed.Add(conversation[i]);
            }

            return new ConversationCut(kept, removed);
        }

        /// <summary>
        /// The length to cut back to when undoing the last turn with the conversation: the checkpoint's recorded length
        /// when it is known and fits, otherwise the start of the last turn, otherwise the whole conversation (nothing cut).
        /// </summary>
        /// <param name="conversation">The conversation. Required.</param>
        /// <param name="recordedLength">The length the checkpoint recorded, or a negative value when unknown.</param>
        /// <returns>The length to keep.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="conversation"/> is null.</exception>
        public static int ResolveKeepCount(IReadOnlyList<ConversationMessage> conversation, int recordedLength)
        {
            ArgumentNullException.ThrowIfNull(conversation);
            if (recordedLength >= 0 && recordedLength <= conversation.Count) return recordedLength;
            int start = FindLastTurnStart(conversation);
            return start >= 0 ? start : conversation.Count;
        }

        #endregion
    }
}
