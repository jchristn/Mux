namespace Mux.Server.Models
{
    /// <summary>A keybinding override projected for editing.</summary>
    public sealed class KeybindingDto
    {
        /// <summary>Command id.</summary>
        public string CommandId { get; set; } = string.Empty;

        /// <summary>Chord, or null/blank to unbind.</summary>
        public string? Chord { get; set; }
    }
}
