namespace Mux.Core.Checkpoints
{
    using System;

    /// <summary>
    /// What a surface remembers about the turn it started last: the prompt as typed and the conversation length when it
    /// started. Lets <see cref="TurnRetryService"/> retry a turn that never reached the conversation (cancelled or
    /// failed) and rerun the typed prompt rather than the expanded one.
    /// </summary>
    public sealed class TurnMarker
    {
        #region Public-Members

        /// <summary>The prompt as the person typed it. Never null.</summary>
        public string Prompt { get; }

        /// <summary>How many messages the conversation held when the turn started. Never negative.</summary>
        public int ConversationLength { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TurnMarker"/> class.
        /// </summary>
        /// <param name="prompt">The typed prompt. Null becomes empty.</param>
        /// <param name="conversationLength">The conversation length at the start of the turn; negative becomes 0.</param>
        public TurnMarker(string? prompt, int conversationLength)
        {
            Prompt = prompt ?? string.Empty;
            ConversationLength = Math.Max(0, conversationLength);
        }

        #endregion
    }
}
