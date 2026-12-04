namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>POST /v3.0/api/endpoints/{id}/rename</c> (required name) and <c>POST /v3.0/api/endpoints/{id}/duplicate</c>
    /// (optional name; blank picks a free "copy" name).
    /// </summary>
    public sealed class EndpointNameRequest
    {
        /// <summary>The name, unique case-insensitively.</summary>
        public string? Name { get; set; }
    }
}
