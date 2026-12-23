namespace Mux.Core.Checkpoints
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// The outcome of <see cref="TurnRetryService.PrepareAsync"/>: the prompt to run again, the conversation to run it
    /// on, and what happened to the files. The caller persists <see cref="Conversation"/> and starts the turn.
    /// </summary>
    public sealed class TurnRetryPlan
    {
        #region Public-Members

        /// <summary>True when there was a turn to retry. When false nothing was changed and the other fields describe the
        /// conversation as it was.</summary>
        public bool CanRetry { get; set; }

        /// <summary>The prompt to run: the edited text when given, otherwise the last prompt. Empty when
        /// <see cref="CanRetry"/> is false.</summary>
        public string Prompt { get; set; } = string.Empty;

        /// <summary>The last turn's prompt as it was, whatever the edit. Empty when there was none.</summary>
        public string OriginalPrompt { get; set; } = string.Empty;

        /// <summary>The conversation with the last turn cut off. Never null.</summary>
        public List<ConversationMessage> Conversation { get; set; } = new List<ConversationMessage>();

        /// <summary>The messages cut (the last turn), in order. Never null; empty when the last turn never reached the
        /// conversation.</summary>
        public List<ConversationMessage> Removed { get; set; } = new List<ConversationMessage>();

        /// <summary>True when a git checkpoint manager was available (a git work tree).</summary>
        public bool FilesAvailable { get; set; }

        /// <summary>True when the files were restored to the state before the last turn.</summary>
        public bool FilesRestored { get; set; }

        /// <summary>True when a checkpoint existed but belonged to a different turn (its recorded conversation length did
        /// not match), so the files were left alone.</summary>
        public bool FilesSkipped { get; set; }

        /// <summary>The label of the checkpoint restored, or null.</summary>
        public string? RestoredLabel { get; set; }

        #endregion
    }
}
