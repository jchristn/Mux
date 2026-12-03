namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A persisted session, projected for the API.
    /// </summary>
    public class SessionSummary
    {
        /// <summary>Session id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Session title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Endpoint name captured with the session.</summary>
        public string EndpointName { get; set; } = string.Empty;

        /// <summary>Model captured with the session.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>UTC creation time.</summary>
        public DateTime CreatedUtc { get; set; } = DateTime.MinValue;

        /// <summary>UTC last-updated time.</summary>
        public DateTime UpdatedUtc { get; set; } = DateTime.MinValue;

        /// <summary>Number of messages in the session's focused conversation.</summary>
        public int MessageCount { get; set; } = 0;

        /// <summary>The working directory the session's tools run in (empty when none was recorded).</summary>
        public string WorkingDirectory { get; set; } = string.Empty;

        /// <summary>The session's freeform labels.</summary>
        public List<string> Labels { get; set; } = new List<string>();

        /// <summary>The session's key/value tags.</summary>
        public List<SessionTagDto> Tags { get; set; } = new List<SessionTagDto>();
    }
}
