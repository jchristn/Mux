namespace Mux.Core.Checkpoints
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// One captured workspace snapshot: the git object id of the dangling snapshot commit, the label it was taken
    /// under, the conversation length at the start of its turn, and, on a redo entry, the messages a conversation
    /// rewind cut. Immutable; produced by <see cref="CheckpointManager"/>.
    /// </summary>
    public sealed class Checkpoint
    {
        #region Public-Members

        /// <summary>
        /// The conversation length recorded when it is not known (a checkpoint recorded without one).
        /// </summary>
        public const int UnknownConversationLength = -1;

        /// <summary>
        /// The git object id of the snapshot commit.
        /// </summary>
        public string Sha { get; }

        /// <summary>
        /// The human-readable label the snapshot was captured under.
        /// </summary>
        public string Label { get; }

        /// <summary>
        /// How many messages the conversation held when the turn started (the index its user message would take),
        /// or <see cref="UnknownConversationLength"/> when the caller did not say. Never below -1.
        /// </summary>
        public int ConversationLength { get; }

        /// <summary>
        /// On a redo entry, the messages an undo with the conversation cut, in order; a redo appends them back.
        /// Empty for a files-only undo and for every undo entry. Never null.
        /// </summary>
        public IReadOnlyList<ConversationMessage> RedoConversation { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="Checkpoint"/> class with no conversation information.
        /// </summary>
        /// <param name="sha">The snapshot commit id. Must not be null or empty.</param>
        /// <param name="label">The human-readable label. Null becomes empty.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="sha"/> is null or empty.</exception>
        public Checkpoint(string sha, string? label)
            : this(sha, label, UnknownConversationLength, null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Checkpoint"/> class.
        /// </summary>
        /// <param name="sha">The snapshot commit id. Must not be null or empty.</param>
        /// <param name="label">The human-readable label. Null becomes empty.</param>
        /// <param name="conversationLength">The conversation length at the start of the turn; any negative value becomes
        /// <see cref="UnknownConversationLength"/>.</param>
        /// <param name="redoConversation">The messages a redo appends back, or null for none. Copied.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="sha"/> is null or empty.</exception>
        public Checkpoint(string sha, string? label, int conversationLength, IEnumerable<ConversationMessage>? redoConversation)
        {
            if (string.IsNullOrWhiteSpace(sha))
            {
                throw new ArgumentException("Checkpoint SHA cannot be null or empty.", nameof(sha));
            }

            Sha = sha;
            Label = label ?? string.Empty;
            ConversationLength = conversationLength < 0 ? UnknownConversationLength : conversationLength;
            RedoConversation = redoConversation == null
                ? Array.Empty<ConversationMessage>()
                : new List<ConversationMessage>(redoConversation).AsReadOnly();
        }

        #endregion
    }
}
