namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Prompts</c> operations.
    /// </summary>
    internal static class PromptsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["PromptProfileDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Profile name."),
                ["IsActive"] = Pbool("Whether this profile is active."),
                ["SystemPrompt"] = Pstr("System prompt override (blank inherits the built-in default)."),
                ["ToolsDisabledPrompt"] = PstrNullable("Tools-disabled system prompt override (blank inherits the default; null on write preserves the stored value)."),
                ["CompactionPrompt"] = PstrNullable("Compaction system prompt override (blank inherits the default; null on write preserves the stored value).")
            }, new Dictionary<string, object?> { ["Name"] = "concise", ["IsActive"] = true, ["SystemPrompt"] = "Be concise and cite files.", ["ToolsDisabledPrompt"] = "", ["CompactionPrompt"] = "" });

            s["PromptCatalogEntryDto"] = Obj(new Dictionary<string, M>
            {
                ["Key"] = Pstr("Stable catalog key (for example `tool.read_file`)."),
                ["Kind"] = Pstr("Kind wire string used to group the entry (for example `tool-description`)."),
                ["Scope"] = Pstr("Where an override is stored: `Profile`, `Global`, or `External`."),
                ["DisplayName"] = Pstr("Short human label."),
                ["Description"] = Pstr("One-line explanation of the prompt's purpose."),
                ["Placeholders"] = Parr(Pstr("A placeholder token."), "Placeholder tokens an override must preserve (for example `{ToolName}`)."),
                ["Default"] = Pstr("The coded default content."),
                ["Effective"] = Pstr("The current effective content (the override when set, otherwise the default)."),
                ["Overridden"] = Pbool("Whether a non-empty override is currently in effect."),
                ["Editable"] = Pbool("Whether this entry can carry an operational override (true only for global-scoped entries).")
            }, new Dictionary<string, object?>
            {
                ["Key"] = "compaction.user", ["Kind"] = "compaction", ["Scope"] = "Global",
                ["DisplayName"] = "Compaction user framing", ["Description"] = "The instruction that introduces the older history to compact.",
                ["Placeholders"] = new object[] { }, ["Default"] = "Compact this older conversation history:",
                ["Effective"] = "Compact this older conversation history:", ["Overridden"] = false, ["Editable"] = true
            });

            s["PromptOverrideDto"] = Obj(new Dictionary<string, M>
            {
                ["Key"] = Pstr("The catalog key to override."),
                ["Content"] = PstrNullable("The override text; blank or null clears the override.")
            }, new Dictionary<string, object?> { ["Key"] = "compaction.user", ["Content"] = "Summarize the earlier conversation below:" });
        }
    }
}
