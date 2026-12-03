namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// A request to create or update (upsert) a saved conversation from the dashboard chat. When
    /// <see cref="Id"/> is empty a new session is created; otherwise the existing session is replaced. A blank
    /// <see cref="Title"/> is derived from the first user message.
    /// </summary>
    public class SessionSaveRequest
    {
        /// <summary>Session id to update; empty to create a new one.</summary>
        public string? Id { get; set; }

        /// <summary>Optional title; blank derives one from the first user message.</summary>
        public string? Title { get; set; }

        /// <summary>Endpoint name to record.</summary>
        public string EndpointName { get; set; } = string.Empty;

        /// <summary>Model to record.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>Optional labels to apply to the session (added; existing labels are preserved).</summary>
        public List<string>? Labels { get; set; }

        /// <summary>Optional tags to upsert on the session (existing tags with other keys are preserved).</summary>
        public List<SessionTagDto>? Tags { get; set; }

        /// <summary>The conversation messages to persist, oldest first.</summary>
        public List<ChatMessageDto> Messages { get; set; } = new List<ChatMessageDto>();
    }
}
