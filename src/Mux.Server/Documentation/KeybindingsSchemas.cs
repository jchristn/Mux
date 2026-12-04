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
                ["commandId"] = Pstr("Command id."),
                ["chord"] = PstrNullable("Chord, or null/blank to unbind.")
            }, new Dictionary<string, object?> { ["commandId"] = "chat.submit", ["chord"] = "Ctrl+Enter" });

            s["KeybindingCommandDto"] = Obj(new Dictionary<string, M>
            {
                ["commandId"] = Pstr("Command id."),
                ["title"] = Pstr("Display title."),
                ["category"] = Pstr("Group."),
                ["defaultChord"] = PstrNullable("Shipped default chord."),
                ["effectiveChord"] = PstrNullable("Chord in effect."),
                ["overridden"] = Pbool("Whether an override is recorded.")
            }, new Dictionary<string, object?> { ["commandId"] = "mux.save", ["title"] = "Save session", ["category"] = "Session", ["defaultChord"] = "ctrl+s", ["effectiveChord"] = "ctrl+s", ["overridden"] = false });
        }
    }
}
