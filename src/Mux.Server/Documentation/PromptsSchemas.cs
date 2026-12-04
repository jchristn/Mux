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
                ["id"] = PstrNullable("The stable record id (prefixed PrettyId); null on a create body."),
                ["revision"] = PstrNullable("The record's revision, for `If-Match` (read-only)."),
                ["name"] = Pstr("Profile name."),
                ["isActive"] = Pbool("Whether this profile is active."),
                ["systemPrompt"] = Pstr("System prompt override (blank inherits the built-in default)."),
                ["toolsDisabledPrompt"] = PstrNullable("Tools-disabled system prompt override (blank inherits the default; null on write preserves the stored value)."),
                ["compactionPrompt"] = PstrNullable("Compaction system prompt override (blank inherits the default; null on write preserves the stored value).")
            }, new Dictionary<string, object?> { ["name"] = "concise", ["isActive"] = true, ["systemPrompt"] = "Be concise and cite files.", ["toolsDisabledPrompt"] = "", ["compactionPrompt"] = "" });

            s["PromptCatalogEntryDto"] = Obj(new Dictionary<string, M>
            {
                ["key"] = Pstr("Stable catalog key (for example `tool.read_file`)."),
                ["kind"] = Pstr("Kind wire string used to group the entry (for example `tool-description`)."),
                ["scope"] = Pstr("Where an override is stored: `Profile`, `Global`, or `External`."),
                ["displayName"] = Pstr("Short human label."),
                ["description"] = Pstr("One-line explanation of the prompt's purpose."),
                ["placeholders"] = Parr(Pstr("A placeholder token."), "Placeholder tokens an override must preserve (for example `{ToolName}`)."),
                ["default"] = Pstr("The coded default content."),
                ["effective"] = Pstr("The current effective content (the override when set, otherwise the default)."),
                ["overridden"] = Pbool("Whether a non-empty override is currently in effect."),
                ["editable"] = Pbool("Whether this entry can carry an operational override (true only for global-scoped entries).")
            }, new Dictionary<string, object?>
            {
                ["key"] = "compaction.user", ["kind"] = "compaction", ["scope"] = "Global",
                ["displayName"] = "Compaction user framing", ["description"] = "The instruction that introduces the older history to compact.",
                ["placeholders"] = new object[] { }, ["default"] = "Compact this older conversation history:",
                ["effective"] = "Compact this older conversation history:", ["overridden"] = false, ["editable"] = true
            });

            s["PromptOverrideDto"] = Obj(new Dictionary<string, M>
            {
                ["content"] = PstrNullable("The override text (required). To restore the default, delete the override.")
            }, new Dictionary<string, object?> { ["content"] = "Summarize the earlier conversation below:" });
        }
    }
}
