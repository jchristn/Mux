namespace Mux.Server.Models
{
    /// <summary>A rendered session export returned for client-side download.</summary>
    public sealed class SessionExportDto
    {
        /// <summary>Format extension (md or html).</summary>
        public string Format { get; set; } = "md";

        /// <summary>Suggested download filename.</summary>
        public string Filename { get; set; } = string.Empty;

        /// <summary>The rendered document content.</summary>
        public string Content { get; set; } = string.Empty;
    }
}
