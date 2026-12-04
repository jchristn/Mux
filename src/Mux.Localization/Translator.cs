namespace Mux.Localization
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    /// <summary>
    /// Resolves catalog keys for one locale. A key missing from the locale falls back to English, then to the key
    /// itself, so a gap is visible rather than blank. Values with placeholders are composite format strings
    /// (<c>{0}</c>, <c>{1}</c>) formatted with the locale's culture. Immutable and thread-safe.
    /// </summary>
    public sealed class Translator
    {
        #region Public-Members

        /// <summary>
        /// The locale this translator resolves for. Never null.
        /// </summary>
        public LocaleInfo Locale
        {
            get { return _Locale; }
        }

        /// <summary>
        /// The culture used for numbers and dates. Never null.
        /// </summary>
        public CultureInfo Culture
        {
            get { return _Culture; }
        }

        /// <summary>
        /// True when the locale is written right to left.
        /// </summary>
        public bool IsRightToLeft
        {
            get { return _Locale.IsRightToLeft; }
        }

        #endregion

        #region Private-Members

        private readonly LocaleInfo _Locale;
        private readonly CultureInfo _Culture;
        private readonly IReadOnlyDictionary<string, string> _Map;
        private readonly IReadOnlyDictionary<string, string> _Fallback;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate a translator for a locale.
        /// </summary>
        /// <param name="localeCode">A supported locale code, a tag <see cref="LocaleRegistry.Match"/> accepts, or
        /// null. Anything unsupported uses English.</param>
        public Translator(string? localeCode)
        {
            LocaleInfo? locale = LocaleRegistry.Find(localeCode) ?? LocaleRegistry.Find(LocaleRegistry.Match(localeCode));
            _Locale = locale ?? LocaleRegistry.Product[0];
            _Culture = ResolveCulture(_Locale.CultureName);
            _Map = TextCatalog.ForLocale(_Locale.Code);
            _Fallback = TextCatalog.ForLocale(LocaleRegistry.SourceLocaleCode);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// True when the key exists in this locale or in English.
        /// </summary>
        /// <param name="key">The key. Null returns false.</param>
        /// <returns>True when the key resolves.</returns>
        public bool Has(string? key)
        {
            if (String.IsNullOrEmpty(key)) return false;
            return _Map.ContainsKey(key) || _Fallback.ContainsKey(key);
        }

        /// <summary>
        /// Resolve a key with no placeholders. The value is returned as written, braces included.
        /// </summary>
        /// <param name="key">The key. Null or empty returns an empty string.</param>
        /// <returns>The localized value, the English value, or the key.</returns>
        public string T(string key)
        {
            if (String.IsNullOrEmpty(key)) return String.Empty;
            return Lookup(key) ?? key;
        }

        /// <summary>
        /// Resolve a key and fill its positional placeholders. Arguments that are numbers or dates are formatted
        /// with <see cref="Culture"/>.
        /// </summary>
        /// <param name="key">The key. Null or empty returns an empty string.</param>
        /// <param name="args">The placeholder values, in order. Null values render empty.</param>
        /// <returns>The formatted value; a malformed value is returned unformatted rather than throwing.</returns>
        public string T(string key, params object?[] args)
        {
            if (String.IsNullOrEmpty(key)) return String.Empty;
            string template = Lookup(key) ?? key;
            return Format(template, args);
        }

        /// <summary>
        /// Resolve a plural key for a count: <c>key_one</c>, <c>key_other</c>, and so on, chosen by the locale's
        /// CLDR rules. Placeholder <c>{0}</c> is the count, formatted with group separators; further arguments
        /// fill <c>{1}</c> onwards.
        /// </summary>
        /// <param name="key">The base key, without a suffix. Null or empty returns an empty string.</param>
        /// <param name="count">The count that selects the form.</param>
        /// <param name="args">Further placeholder values for <c>{1}</c> onwards.</param>
        /// <returns>The formatted value; the key when no form exists in this locale or English.</returns>
        public string Plural(string key, long count, params object?[] args)
        {
            if (String.IsNullOrEmpty(key)) return String.Empty;
            string? template = PluralTemplate(key, count);
            object?[] all = new object?[(args == null ? 0 : args.Length) + 1];
            all[0] = count.ToString("#,##0", _Culture);
            if (args != null) Array.Copy(args, 0, all, 1, args.Length);
            return Format(template ?? key, all);
        }

        #endregion

        #region Private-Methods

        private string? Lookup(string key)
        {
            if (_Map.TryGetValue(key, out string? value)) return value;
            if (_Fallback.TryGetValue(key, out string? fallback)) return fallback;
            return null;
        }

        private string? PluralTemplate(string key, long count)
        {
            string localeKey = key + PluralRules.Suffix(PluralRules.Select(_Locale.Code, count));
            if (_Map.TryGetValue(localeKey, out string? exact)) return exact;
            if (_Map.TryGetValue(key + "_other", out string? other)) return other;
            string englishKey = key + PluralRules.Suffix(PluralRules.Select(LocaleRegistry.SourceLocaleCode, count));
            if (_Fallback.TryGetValue(englishKey, out string? english)) return english;
            if (_Fallback.TryGetValue(key + "_other", out string? englishOther)) return englishOther;
            return null;
        }

        private string Format(string template, object?[]? args)
        {
            if (args == null || args.Length == 0) return template;
            try
            {
                return String.Format(_Culture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        private static CultureInfo ResolveCulture(string name)
        {
            try
            {
                return CultureInfo.GetCultureInfo(name);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }

        #endregion
    }
}
