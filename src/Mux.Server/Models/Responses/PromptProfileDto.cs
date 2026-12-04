namespace Mux.Server.Models
{
    /// <summary>A prompt profile projected for editing. All three prompt fields are editable; a blank field
    /// inherits the built-in default for that prompt.</summary>
    public sealed class PromptProfileDto : IRecordDto
    {
        /// <summary>Profile name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The stable record id; null on a create body.</summary>
        public string? Id { get; set; }

        /// <summary>The record's revision for <c>If-Match</c> (read-only).</summary>
        public string? Revision { get; set; }

        /// <summary>Whether this profile is active.</summary>
        public bool IsActive { get; set; }

        /// <summary>System prompt override (blank inherits the built-in default).</summary>
        public string SystemPrompt { get; set; } = string.Empty;

        /// <summary>Tools-disabled system prompt override (blank inherits the built-in default). Null (omitted
        /// on write) preserves the stored value, so a partial update never clears it; blank clears it.</summary>
        public string? ToolsDisabledPrompt { get; set; }

        /// <summary>Compaction system prompt override (blank inherits the built-in default). Null (omitted on
        /// write) preserves the stored value, so a partial update never clears it; blank clears it.</summary>
        public string? CompactionPrompt { get; set; }
    }
}
