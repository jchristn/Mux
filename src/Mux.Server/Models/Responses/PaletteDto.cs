namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Theming;

    /// <summary>
    /// One palette on the wire. <see cref="Colors"/> maps each role name (<c>background</c>, <c>surface</c>,
    /// <c>surfaceAlt</c>, <c>border</c>, <c>text</c>, <c>muted</c>, <c>accent</c>, <c>accentText</c>,
    /// <c>cursor</c>, <c>selection</c>, <c>success</c>, <c>warning</c>, <c>error</c>, <c>info</c>) to a hex color.
    /// </summary>
    public sealed class PaletteDto
    {
        /// <summary>
        /// The palette id.
        /// </summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// The display name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// True for a dark palette.
        /// </summary>
        public bool Dark { get; set; } = true;

        /// <summary>
        /// True for a palette that ships with mux (read-only).
        /// </summary>
        public bool BuiltIn { get; set; }

        /// <summary>
        /// For a custom palette, the palette that supplies colors it leaves out.
        /// </summary>
        public string? Base { get; set; }

        /// <summary>
        /// Role name to hex color.
        /// </summary>
        public Dictionary<string, string?> Colors { get; set; } = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Converts a palette to its wire form.
        /// </summary>
        /// <param name="palette">The palette.</param>
        /// <returns>The DTO.</returns>
        public static PaletteDto FromPalette(ColorPalette palette)
        {
            PaletteDto dto = new PaletteDto
            {
                Id = palette.Id,
                Name = palette.Name,
                Dark = palette.Dark,
                BuiltIn = palette.BuiltIn,
                Base = palette.BuiltIn ? null : palette.Base
            };

            foreach (string role in ColorPaletteColors.RoleNames)
            {
                dto.Colors[role] = palette.Colors.Get(role);
            }

            return dto;
        }

        /// <summary>
        /// Converts the wire form to a palette (unknown role names are ignored).
        /// </summary>
        /// <returns>The palette.</returns>
        public ColorPalette ToPalette()
        {
            ColorPalette palette = new ColorPalette { Id = Id ?? string.Empty, Name = Name ?? string.Empty, Dark = Dark, Base = Base };
            if (Colors != null)
            {
                foreach (string role in ColorPaletteColors.RoleNames)
                {
                    if (Colors.TryGetValue(role, out string? value) && !string.IsNullOrWhiteSpace(value))
                    {
                        palette.Colors.Set(role, value);
                    }
                }
            }

            return palette;
        }
    }
}
