namespace Mux.Localization
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The supported locales: the twelve product locales Mux Cloud also ships, then the two pseudo-locales. English
    /// is the source and the fallback for every other locale. Thread-safe; the lists are built once and read-only.
    /// </summary>
    public static class LocaleRegistry
    {
        #region Public-Members

        /// <summary>
        /// The source locale code, <c>en</c>. Every key exists in it, and every other locale falls back to it.
        /// </summary>
        public const string SourceLocaleCode = "en";

        /// <summary>
        /// The expansion pseudo-locale code: accented English about 35 percent longer.
        /// </summary>
        public const string PseudoExpansionCode = "qps-ploc";

        /// <summary>
        /// The right-to-left pseudo-locale code: English wrapped in a right-to-left override.
        /// </summary>
        public const string PseudoRightToLeftCode = "qps-rtl";

        /// <summary>
        /// Every locale, product locales first (in picker order), then the pseudo-locales.
        /// </summary>
        public static IReadOnlyList<LocaleInfo> All
        {
            get { return _All; }
        }

        /// <summary>
        /// The twelve product locales, without the pseudo-locales.
        /// </summary>
        public static IReadOnlyList<LocaleInfo> Product
        {
            get { return _Product; }
        }

        #endregion

        #region Private-Members

        private static readonly IReadOnlyList<LocaleInfo> _Product = new List<LocaleInfo>
        {
            new LocaleInfo("en", "English", "English", false, "en-US", false),
            new LocaleInfo("es", "Spanish", "Español", false, "es-ES", false),
            new LocaleInfo("pt", "Portuguese", "Português", false, "pt-BR", false),
            new LocaleInfo("fr", "French", "Français", false, "fr-FR", false),
            new LocaleInfo("it", "Italian", "Italiano", false, "it-IT", false),
            new LocaleInfo("de", "German", "Deutsch", false, "de-DE", false),
            new LocaleInfo("zh", "Mandarin Chinese", "中文", false, "zh-CN", false),
            new LocaleInfo("ar", "Arabic", "العربية", true, "ar-SA", false),
            new LocaleInfo("ru", "Russian", "Русский", false, "ru-RU", false),
            new LocaleInfo("ms", "Malay", "Bahasa Melayu", false, "ms-MY", false),
            new LocaleInfo("hi", "Hindi", "हिन्दी", false, "hi-IN", false),
            new LocaleInfo("ja", "Japanese", "日本語", false, "ja-JP", false)
        }.AsReadOnly();

        private static readonly IReadOnlyList<LocaleInfo> _All = BuildAll();

        private static readonly Dictionary<string, string> _Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "zh-cn", "zh" },
            { "zh-hans", "zh" },
            { "zh-sg", "zh" },
            { "pt-br", "pt" },
            { "pt-pt", "pt" }
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Find a locale by its exact code, ignoring case.
        /// </summary>
        /// <param name="code">The code. Null returns null.</param>
        /// <returns>The locale, or null when the code is not supported.</returns>
        public static LocaleInfo? Find(string? code)
        {
            if (String.IsNullOrWhiteSpace(code)) return null;
            string trimmed = code.Trim();
            foreach (LocaleInfo locale in _All)
            {
                if (String.Equals(locale.Code, trimmed, StringComparison.OrdinalIgnoreCase)) return locale;
            }

            return null;
        }

        /// <summary>
        /// Map a BCP 47 tag or POSIX locale name (<c>de-AT</c>, <c>pt_BR.UTF-8</c>, <c>zh-Hans</c>) to a supported
        /// locale code. Pseudo-locales match only by their exact code.
        /// </summary>
        /// <param name="tag">The tag. Null or empty returns null.</param>
        /// <returns>The supported code, or null when no supported locale matches.</returns>
        public static string? Match(string? tag)
        {
            if (String.IsNullOrWhiteSpace(tag)) return null;
            string cleaned = tag.Trim();
            int dot = cleaned.IndexOfAny(new char[] { '.', '@' });
            if (dot >= 0) cleaned = cleaned.Substring(0, dot);
            cleaned = cleaned.Replace('_', '-');
            if (cleaned.Length == 0) return null;

            LocaleInfo? exact = Find(cleaned);
            if (exact != null) return exact.Code;
            if (_Aliases.TryGetValue(cleaned, out string? alias)) return alias;

            int dash = cleaned.IndexOf('-');
            string language = dash > 0 ? cleaned.Substring(0, dash) : cleaned;
            if (_Aliases.TryGetValue(language, out string? languageAlias)) return languageAlias;
            foreach (LocaleInfo locale in _Product)
            {
                if (String.Equals(locale.Code, language, StringComparison.OrdinalIgnoreCase)) return locale.Code;
            }

            return null;
        }

        #endregion

        #region Private-Methods

        private static IReadOnlyList<LocaleInfo> BuildAll()
        {
            List<LocaleInfo> all = new List<LocaleInfo>(_Product);
            all.Add(new LocaleInfo(PseudoExpansionCode, "Pseudo (expansion)", "Ƥşḗŭḓǿ", false, "en-US", true));
            all.Add(new LocaleInfo(PseudoRightToLeftCode, "Pseudo (RTL)", "Pseudo RTL", true, "en-US", true));
            return all.AsReadOnly();
        }

        #endregion
    }
}
