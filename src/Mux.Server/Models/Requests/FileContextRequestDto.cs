namespace Mux.Server.Models
{
    /// <summary>A request to build a model-context block from a file's contents. Omitted fields fall back to
    /// the server's <c>context</c> settings.</summary>
    public sealed class FileContextRequestDto
    {
        /// <summary>The file path (used for the map note and outline heuristics).</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>The full file contents.</summary>
        public string Content { get; set; } = string.Empty;

        /// <summary>Large-file mode: <c>map</c>, <c>summarize</c>, or <c>truncate</c>. Null uses the configured default.</summary>
        public string? Mode { get; set; }

        /// <summary>The endpoint whose context window sizes the inline threshold (and, for summarize, runs the
        /// summarizer). Null or unknown uses the default endpoint.</summary>
        public string? EndpointName { get; set; }

        /// <summary>Explicit inline size gate in bytes; overrides the context-window-derived threshold. Null derives it from the endpoint's context window.</summary>
        public int? InlineThresholdBytes { get; set; }

        /// <summary>Leading lines to include in a map/truncation. Null uses a default.</summary>
        public int? HeadLines { get; set; }

        /// <summary>Lines per summarizer chunk. Null uses the configured default.</summary>
        public int? SummaryChunkLines { get; set; }
    }
}
