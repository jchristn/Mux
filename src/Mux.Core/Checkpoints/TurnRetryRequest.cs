namespace Mux.Core.Checkpoints
{
    /// <summary>
    /// What a retry asks for: <see cref="TurnRetryService.PrepareAsync"/> input.
    /// </summary>
    public sealed class TurnRetryRequest
    {
        #region Public-Members

        /// <summary>Replacement prompt text, or null or blank to rerun the last prompt. Trimmed.</summary>
        public string? EditedPrompt { get; set; }

        /// <summary>The surface's record of the turn it started last, or null when it has none (a resumed or remote
        /// conversation). Used only while it still matches the conversation.</summary>
        public TurnMarker? LastTurn { get; set; }

        /// <summary>Whether to restore the files the last turn changed when a checkpoint for it exists. Default true.</summary>
        public bool RestoreFiles { get; set; } = true;

        #endregion
    }
}
