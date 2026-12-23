namespace Mux.Core.Checkpoints
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// The result of <see cref="CheckpointManager.UndoWithConversationAsync"/>: the checkpoint restored and the
    /// conversation after the cut.
    /// </summary>
    public sealed class TurnRewindResult
    {
        #region Public-Members

        /// <summary>The checkpoint whose files were restored, or null when there was nothing to undo.</summary>
        public Checkpoint? Restored { get; }

        /// <summary>The conversation after the cut. Never null; the whole conversation when nothing was undone.</summary>
        public List<ConversationMessage> Conversation { get; }

        /// <summary>The messages cut, in order. Never null.</summary>
        public List<ConversationMessage> Removed { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TurnRewindResult"/> class.
        /// </summary>
        /// <param name="restored">The checkpoint restored, or null.</param>
        /// <param name="cut">The conversation cut. Required.</param>
        /// <exception cref="ArgumentNullException"><paramref name="cut"/> is null.</exception>
        public TurnRewindResult(Checkpoint? restored, ConversationCut cut)
        {
            ArgumentNullException.ThrowIfNull(cut);
            Restored = restored;
            Conversation = cut.Kept;
            Removed = cut.Removed;
        }

        #endregion
    }
}
