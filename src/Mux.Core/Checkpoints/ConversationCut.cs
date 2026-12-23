namespace Mux.Core.Checkpoints
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// A conversation split at a length by <see cref="ConversationRewind.Cut"/>: the messages kept and the messages cut.
    /// </summary>
    public sealed class ConversationCut
    {
        #region Public-Members

        /// <summary>The leading messages kept, in order. Never null.</summary>
        public List<ConversationMessage> Kept { get; }

        /// <summary>The trailing messages cut, in order. Never null; empty when nothing was cut.</summary>
        public List<ConversationMessage> Removed { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ConversationCut"/> class.
        /// </summary>
        /// <param name="kept">The kept messages. Required.</param>
        /// <param name="removed">The cut messages. Required.</param>
        /// <exception cref="ArgumentNullException">Either argument is null.</exception>
        public ConversationCut(List<ConversationMessage> kept, List<ConversationMessage> removed)
        {
            Kept = kept ?? throw new ArgumentNullException(nameof(kept));
            Removed = removed ?? throw new ArgumentNullException(nameof(removed));
        }

        #endregion
    }
}
