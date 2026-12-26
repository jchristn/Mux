namespace Mux.Core.Llm
{
    using Mux.Core.Agent;
    using Pp = PolyPrompt.Models;

    /// <summary>
    /// The outcome of opening a completion stream: the provider's response, or the error to report when no response could
    /// be had. The response may itself be unsuccessful (an HTTP error status).
    /// </summary>
    internal sealed class LlmStreamOpening
    {
        /// <summary>The provider's response. Null when <see cref="Error"/> is set.</summary>
        internal Pp.ToolChatStreamingResponse? Response { get; init; } = null;

        /// <summary>The connection error to report, or null when the provider answered.</summary>
        internal ErrorEvent? Error { get; init; } = null;
    }
}
