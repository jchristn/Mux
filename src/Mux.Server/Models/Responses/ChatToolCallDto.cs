namespace Mux.Server.Models
{
    using Mux.Core.Models;

    /// <summary>
    /// A tool call requested by the assistant, projected for the dashboard so a persisted conversation's
    /// tool-call structure survives a round trip through the web surface.
    /// </summary>
    public class ChatToolCallDto
    {
        /// <summary>The tool-call id (correlates the call with its result message).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>The tool name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The raw JSON arguments string.</summary>
        public string Arguments { get; set; } = string.Empty;

        /// <summary>Opaque provider thought signature (Gemini 3) to replay with the call, or null.</summary>
        public string? ThoughtSignature { get; set; } = null;
    }
}
