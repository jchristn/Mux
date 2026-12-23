namespace Mux.Server.Models
{
    /// <summary>
    /// The optional body of <c>POST /v3.0/api/sessions/{id}/retry</c>.
    /// </summary>
    public class SessionRetryRequest
    {
        /// <summary>Replacement prompt text. Null or blank reruns the last prompt.</summary>
        public string? Prompt { get; set; }

        /// <summary>
        /// Whether to restore the files the last turn changed (git work trees only). Null or omitted means true.
        /// </summary>
        public bool? RestoreFiles { get; set; }
    }
}
