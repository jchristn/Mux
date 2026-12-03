namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>One operational-prompt catalog entry projected for the dashboard: its metadata, coded default,
    /// current effective value, and whether an override is in effect.</summary>
    public sealed class PromptCatalogEntryDto
    {
        /// <summary>Stable catalog key (for example <c>tool.read_file</c>).</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Kind wire string used to group the entry (for example <c>tool-description</c>).</summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>Where an override is stored: <c>Profile</c>, <c>Global</c>, or <c>External</c>.</summary>
        public string Scope { get; set; } = string.Empty;

        /// <summary>Short human label.</summary>
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>One-line explanation of the prompt's purpose.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Placeholder tokens an override must preserve (for example <c>{ToolName}</c>).</summary>
        public List<string> Placeholders { get; set; } = new List<string>();

        /// <summary>The coded default content.</summary>
        public string Default { get; set; } = string.Empty;

        /// <summary>The current effective content (the override when set, otherwise the default).</summary>
        public string Effective { get; set; } = string.Empty;

        /// <summary>Whether a non-empty override is currently in effect.</summary>
        public bool Overridden { get; set; }

        /// <summary>Whether this entry can carry an operational override (true only for global-scoped entries).</summary>
        public bool Editable { get; set; }
    }
}
