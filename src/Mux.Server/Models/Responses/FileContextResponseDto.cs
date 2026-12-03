namespace Mux.Server.Models
{
    using Mux.Core.Models;

    /// <summary>A built file-context block.</summary>
    public sealed class FileContextResponseDto
    {
        /// <summary>The context block text to feed the model.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>The mode actually used: <c>map</c>, <c>summarize</c>, or <c>truncate</c>.</summary>
        public string Mode { get; set; } = string.Empty;

        /// <summary>Whether the file was small enough to be inlined whole.</summary>
        public bool Inlined { get; set; }

        /// <summary>The number of outline entries emitted.</summary>
        public int OutlineEntryCount { get; set; }

        /// <summary>Whether a summary was served from the cache.</summary>
        public bool FromCache { get; set; }
    }
}
