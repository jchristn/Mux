namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>POST /v3.0/api/runs/{runId}/steer</c>: a message for the running turn.
    /// </summary>
    public sealed class RunSteerRequest
    {
        /// <summary>The message. Required; trimmed; at most 32768 characters. Default empty, which the route refuses.</summary>
        public string Text { get; set; } = string.Empty;
    }
}
