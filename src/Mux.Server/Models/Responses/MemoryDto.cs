namespace Mux.Server.Models
{
    using System;

    /// <summary>
    /// One persistent memory as returned by <c>/v3.0/api/memories</c>.
    /// </summary>
    public sealed class MemoryDto
    {
        /// <summary>The memory's id: its slug, unique within its scope. The path id of <c>/v3.0/api/memories/{id}</c>.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>The memory's name as written; the slug when none was recorded.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary><c>project</c> or <c>global</c>.</summary>
        public string Scope { get; set; } = "project";

        /// <summary>The one-line description shown in the prompt index.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>The full text.</summary>
        public string Content { get; set; } = string.Empty;

        /// <summary>When the memory was created (UTC).</summary>
        public DateTime CreatedUtc { get; set; }

        /// <summary>When the memory was last changed (UTC).</summary>
        public DateTime UpdatedUtc { get; set; }
    }
}
