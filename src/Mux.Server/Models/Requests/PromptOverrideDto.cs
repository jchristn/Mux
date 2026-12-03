namespace Mux.Server.Models
{
    /// <summary>A request to set or clear one operational-prompt override. A blank or null <see cref="Content"/>
    /// clears the override (restoring the default).</summary>
    public sealed class PromptOverrideDto
    {
        /// <summary>The catalog key to override.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>The override text; blank or null clears the override.</summary>
        public string? Content { get; set; }
    }
}
