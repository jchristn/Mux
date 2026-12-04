namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>PUT /v3.0/api/memories/{id}</c>. The memory keeps its name and scope.
    /// </summary>
    public sealed class MemoryUpdateRequest
    {
        /// <summary>The new one-line description; null or blank derives one from the content.</summary>
        public string? Description { get; set; } = null;

        /// <summary>The new full text.</summary>
        public string? Content { get; set; } = null;
    }
}
