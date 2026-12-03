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
            M colorMap = new M { Type = "object", Description = "Role name (background, surface, surfaceAlt, border, text, muted, accent, accentText, cursor, selection, success, warning, error, info) to a `#rrggbb` color." };
            s["PaletteDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("Palette id (kebab-case)."),
                ["Name"] = Pstr("Display name."),
                ["Dark"] = Pbool("True for a dark palette."),
                ["BuiltIn"] = Pbool("True for a palette that ships with mux (read-only)."),
                ["Base"] = PstrNullable("For a custom palette, the palette that supplies colors it leaves out."),
                ["Colors"] = colorMap
            }, new Dictionary<string, object?> { ["Id"] = "midnight", ["Name"] = "Midnight", ["Dark"] = true, ["BuiltIn"] = true });

            s["PaletteListDto"] = Obj(new Dictionary<string, M>
            {
                ["Active"] = PstrNullable("The chosen palette id, `system`, or null when none has been chosen."),
                ["DefaultId"] = Pstr("The default palette id (`mux`)."),
                ["CursorBlink"] = Pbool("Whether the TUI caret blinks."),
                ["Palettes"] = Parr(Ref("PaletteDto"), "Every palette, built-ins first.")
            });

            s["PaletteActiveRequest"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("A palette id or `system`.")
            }, new Dictionary<string, object?> { ["Id"] = "ocean" }, new List<string> { "Id" });

            s["PaletteSaveRequest"] = Obj(new Dictionary<string, M>
            {
                ["Palette"] = Ref("PaletteDto"),
                ["Activate"] = Pbool("Also make it the active palette.")
            }, null, new List<string> { "Palette" });
        }
    }
}
