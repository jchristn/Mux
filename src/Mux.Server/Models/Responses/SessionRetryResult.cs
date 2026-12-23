namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// The answer to <c>POST /v3.0/api/sessions/{id}/retry</c>: the prompt to run again, the shorter conversation, and
    /// what happened to the files.
    /// </summary>
    public class SessionRetryResult
    {
        /// <summary>The session.</summary>
        public string SessionId { get; set; } = string.Empty;

        /// <summary>The prompt to run again: the edited text, or the original.</summary>
        public string Prompt { get; set; } = string.Empty;

        /// <summary>The last turn's prompt as it was saved.</summary>
        public string OriginalPrompt { get; set; } = string.Empty;

        /// <summary>Messages before the rewind.</summary>
        public int MessagesBefore { get; set; }

        /// <summary>Messages after the rewind.</summary>
        public int MessagesAfter { get; set; }

        /// <summary>Messages cut.</summary>
        public int RemovedCount { get; set; }

        /// <summary>Whether the working directory is a git work tree.</summary>
        public bool IsRepository { get; set; }

        /// <summary>Whether the files were restored to the state before the last turn.</summary>
        public bool FilesRestored { get; set; }

        /// <summary>True when the newest checkpoint belonged to a different turn, so the files were left alone.</summary>
        public bool FilesSkipped { get; set; }

        /// <summary>The conversation after the rewind, oldest first.</summary>
        public List<ChatMessageDto> Messages { get; set; } = new List<ChatMessageDto>();
    }
}
