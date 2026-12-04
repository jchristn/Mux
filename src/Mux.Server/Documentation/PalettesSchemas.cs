namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Palettes</c> operations.
    /// </summary>
    internal static class PalettesSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            M colorMap = Map(PstrNullable("A `#rrggbb` color."), "Role name (background, surface, surfaceAlt, border, text, muted, accent, accentText, cursor, selection, success, warning, error, info) to a `#rrggbb` color.");
            s["PaletteDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Palette id (kebab-case)."),
                ["name"] = Pstr("Display name."),
                ["dark"] = Pbool("True for a dark palette."),
                ["builtIn"] = Pbool("True for a palette that ships with mux (read-only)."),
                ["base"] = PstrNullable("For a custom palette, the palette that supplies colors it leaves out."),
                ["colors"] = colorMap
            }, new Dictionary<string, object?> { ["id"] = "midnight", ["name"] = "Midnight", ["dark"] = true, ["builtIn"] = true });

            s["PaletteActiveDto"] = Obj(new Dictionary<string, M>
            {
                ["active"] = PstrNullable("The chosen palette id, `system`, or null when none is chosen."),
                ["defaultId"] = Pstr("The default palette id."),
                ["cursorBlink"] = Pbool("Whether the TUI caret blinks.")
            }, new Dictionary<string, object?> { ["active"] = "mux", ["defaultId"] = "mux", ["cursorBlink"] = true });

            s["PaletteActiveRequest"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("A palette id or `system` (required).")
            }, new Dictionary<string, object?> { ["id"] = "ocean" }, new List<string> { "id" });
        }
    }
}
