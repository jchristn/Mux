namespace Mux.Server.Models
{
    using Mux.Core.Theming;

    /// <summary>
    /// The palette choice: <c>GET</c> and <c>PUT /v3.0/api/palettes/active</c>.
    /// </summary>
    public sealed class PaletteActiveDto
    {
        /// <summary>
        /// The chosen palette id (<c>system</c> or a palette id), or null when none has been chosen yet.
        /// </summary>
        public string? Active { get; set; }

        /// <summary>
        /// The default palette id (<c>mux</c>).
        /// </summary>
        public string DefaultId { get; set; } = ColorPaletteCatalog.DefaultId;

        /// <summary>
        /// Whether text cursors blink.
        /// </summary>
        public bool CursorBlink { get; set; } = true;
    }
}
