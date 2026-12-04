namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>PUT /v3.0/api/palettes/active</c>.
    /// </summary>
    public sealed class PaletteActiveRequest
    {
        /// <summary>
        /// The palette id, or <c>system</c>.
        /// </summary>
        public string? Id { get; set; }
    }
}
