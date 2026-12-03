namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>
    /// The full contents of a saved conversation, returned when the dashboard opens one to continue it.
    /// </summary>
    public class SessionDetailDto
    {
        /// <summary>Session id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Session title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Endpoint name captured with the session.</summary>
        public string EndpointName { get; set; } = string.Empty;

        /// <summary>Model captured with the session.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>The session's freeform labels.</summary>
        public List<string> Labels { get; set; } = new List<string>();

        /// <summary>The session's key/value tags.</summary>
        public List<SessionTagDto> Tags { get; set; } = new List<SessionTagDto>();

        /// <summary>The working directory the session's tools run in (empty when none was recorded).</summary>
        public string WorkingDirectory { get; set; } = string.Empty;

        /// <summary>The conversation messages, oldest first.</summary>
        public List<ChatMessageDto> Messages { get; set; } = new List<ChatMessageDto>();
    }
}
