namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Keybindings</c> operations.
    /// </summary>
    internal static class KeybindingsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["KeybindingDto"] = Obj(new Dictionary<string, M>
            {
                ["CommandId"] = Pstr("Command id."),
                ["Chord"] = PstrNullable("Chord, or null/blank to unbind.")
            }, new Dictionary<string, object?> { ["CommandId"] = "chat.submit", ["Chord"] = "Ctrl+Enter" });

            s["KeybindingCommandDto"] = Obj(new Dictionary<string, M>
            {
                ["CommandId"] = Pstr("Command id."),
                ["Title"] = Pstr("Display title."),
                ["Category"] = Pstr("Group."),
                ["DefaultChord"] = PstrNullable("Shipped default chord."),
                ["EffectiveChord"] = PstrNullable("Chord in effect."),
                ["Overridden"] = Pbool("Whether an override is recorded.")
            }, new Dictionary<string, object?> { ["CommandId"] = "mux.save", ["Title"] = "Save session", ["Category"] = "Session", ["DefaultChord"] = "ctrl+s", ["EffectiveChord"] = "ctrl+s", ["Overridden"] = false });
        }
    }
}
