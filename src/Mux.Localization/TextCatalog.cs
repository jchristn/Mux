namespace Mux.Localization
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Reflection;
    using System.Text.Json;

    /// <summary>
    /// The compiled-in string catalog: every <c>Catalog/&lt;locale&gt;/*.json</c> file embedded in this assembly,
    /// merged per locale. The pseudo-locales are generated from English on first use. Each locale loads once, on
    /// first use; the maps are read-only afterwards. Thread-safe.
    /// </summary>
    public static class TextCatalog
    {
        #region Private-Members

        private const string _ResourcePrefix = "MuxCatalog/";
        private static readonly object _Lock = new object();
        private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> _Loaded = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        #endregion

        #region Public-Methods

        /// <summary>
        /// The merged key-to-value map of a locale. A pseudo-locale returns the transformed English map. An
        /// unsupported code returns an empty map.
        /// </summary>
        /// <param name="localeCode">The locale code. Required.</param>
        /// <returns>The read-only map; keys compare ordinally.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="localeCode"/> is null.</exception>
        /// <exception cref="InvalidDataException">Thrown when an embedded catalog file is not a flat JSON object of
        /// strings, or a key appears in two files of one locale.</exception>
        public static IReadOnlyDictionary<string, string> ForLocale(string localeCode)
        {
            if (localeCode == null) throw new ArgumentNullException(nameof(localeCode));
            lock (_Lock)
            {
                if (_Loaded.TryGetValue(localeCode, out IReadOnlyDictionary<string, string>? cached)) return cached;
                IReadOnlyDictionary<string, string> built = Build(localeCode);
                _Loaded[localeCode] = built;
                return built;
            }
        }

        /// <summary>
        /// The catalog files embedded for a locale, as logical names relative to the locale folder (for example
        /// <c>tui.json</c>), sorted ordinally.
        /// </summary>
        /// <param name="localeCode">The locale code. Required.</param>
        /// <returns>The file names; empty for a pseudo-locale or an unsupported code.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="localeCode"/> is null.</exception>
        public static IReadOnlyList<string> FilesFor(string localeCode)
        {
            if (localeCode == null) throw new ArgumentNullException(nameof(localeCode));
            List<string> files = new List<string>();
            string prefix = _ResourcePrefix + localeCode + "/";
            foreach (string name in Assembly.GetExecutingAssembly().GetManifestResourceNames())
            {
                string normalized = name.Replace('\\', '/');
                if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) files.Add(normalized.Substring(prefix.Length));
            }

            files.Sort(StringComparer.Ordinal);
            return files;
        }

        #endregion

        #region Private-Methods

        private static IReadOnlyDictionary<string, string> Build(string localeCode)
        {
            if (String.Equals(localeCode, LocaleRegistry.PseudoExpansionCode, StringComparison.OrdinalIgnoreCase))
            {
                return Transform(ForLocale(LocaleRegistry.SourceLocaleCode), true);
            }

            if (String.Equals(localeCode, LocaleRegistry.PseudoRightToLeftCode, StringComparison.OrdinalIgnoreCase))
            {
                return Transform(ForLocale(LocaleRegistry.SourceLocaleCode), false);
            }

            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            Assembly assembly = Assembly.GetExecutingAssembly();
            string prefix = _ResourcePrefix + localeCode + "/";
            foreach (string name in assembly.GetManifestResourceNames())
            {
                string normalized = name.Replace('\\', '/');
                if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                using (Stream? stream = assembly.GetManifestResourceStream(name))
                {
                    if (stream == null) continue;
                    ReadInto(map, stream, normalized);
                }
            }

            return map;
        }

        private static void ReadInto(Dictionary<string, string> map, Stream stream, string source)
        {
            using (JsonDocument document = JsonDocument.Parse(stream))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException("Catalog file " + source + " must be a JSON object.");
                }

                foreach (JsonProperty property in document.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind != JsonValueKind.String)
                    {
                        throw new InvalidDataException("Catalog file " + source + " key " + property.Name + " must be a string.");
                    }

                    if (map.ContainsKey(property.Name))
                    {
                        throw new InvalidDataException("Catalog key " + property.Name + " appears twice (again in " + source + ").");
                    }

                    map[property.Name] = property.Value.GetString() ?? String.Empty;
                }
            }
        }

        private static IReadOnlyDictionary<string, string> Transform(IReadOnlyDictionary<string, string> source, bool expand)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> entry in source)
            {
                map[entry.Key] = expand ? PseudoLocalizer.Expand(entry.Value) : PseudoLocalizer.RightToLeft(entry.Value);
            }

            return map;
        }

        #endregion
    }
}
