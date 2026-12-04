namespace Mux.Localization
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Validates a set of locale maps against English, the rules in <c>docs/I18N.md</c>: every locale has exactly
    /// English's keys, a plural key carries exactly its language's CLDR categories, placeholders match English, no
    /// value is empty or holds an em-dash, and every value with placeholders is a valid composite format string.
    /// Used by the catalog suite and by <c>scripts/check-i18n.cs</c>. Thread-safe; holds no state.
    /// </summary>
    public static class CatalogValidator
    {
        #region Private-Members

        private static readonly Regex _Placeholder = new Regex(@"(?<!\{)\{(\d+)(?:[,:][^}]*)?\}(?!\})", RegexOptions.Compiled);
        private static readonly string[] _Suffixes = { "_zero", "_one", "_two", "_few", "_many", "_other" };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Validate locale maps.
        /// </summary>
        /// <param name="maps">Locale code to its key-to-value map. Must include <c>en</c>. Required.</param>
        /// <returns>One message per problem; empty when the catalog is clean.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="maps"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="maps"/> has no <c>en</c> map.</exception>
        public static List<string> Validate(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> maps)
        {
            if (maps == null) throw new ArgumentNullException(nameof(maps));
            if (!maps.TryGetValue(LocaleRegistry.SourceLocaleCode, out IReadOnlyDictionary<string, string>? english))
            {
                throw new ArgumentException("The maps must include the English source.", nameof(maps));
            }

            List<string> problems = new List<string>();
            Dictionary<string, List<string>> pluralForms = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            HashSet<string> singular = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in english.Keys)
            {
                string? baseKey = PluralBase(key);
                if (baseKey == null)
                {
                    singular.Add(key);
                    continue;
                }

                if (!pluralForms.TryGetValue(baseKey, out List<string>? forms))
                {
                    forms = new List<string>();
                    pluralForms[baseKey] = forms;
                }

                forms.Add(key);
            }

            foreach (KeyValuePair<string, List<string>> plural in pluralForms)
            {
                if (!english.ContainsKey(plural.Key + "_one") || !english.ContainsKey(plural.Key + "_other"))
                {
                    problems.Add("en: plural " + plural.Key + " needs exactly _one and _other.");
                }
            }

            foreach (KeyValuePair<string, IReadOnlyDictionary<string, string>> locale in maps)
            {
                CheckLocale(locale.Key, locale.Value, english, singular, pluralForms, problems);
            }

            return problems;
        }

        /// <summary>
        /// The placeholder indexes a value uses (<c>{0}</c>, <c>{1:N0}</c>), sorted ascending without duplicates.
        /// </summary>
        /// <param name="value">The value. Null returns an empty list.</param>
        /// <returns>The indexes.</returns>
        public static List<int> Placeholders(string? value)
        {
            SortedSet<int> found = new SortedSet<int>();
            if (!String.IsNullOrEmpty(value))
            {
                foreach (Match match in _Placeholder.Matches(value))
                {
                    found.Add(Int32.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
                }
            }

            return new List<int>(found);
        }

        /// <summary>
        /// The base key of a plural form (<c>a.b_one</c> is <c>a.b</c>), or null when the key has no plural suffix.
        /// </summary>
        /// <param name="key">The key. Null returns null.</param>
        /// <returns>The base key, or null.</returns>
        public static string? PluralBase(string? key)
        {
            if (String.IsNullOrEmpty(key)) return null;
            foreach (string suffix in _Suffixes)
            {
                if (key.EndsWith(suffix, StringComparison.Ordinal) && key.Length > suffix.Length) return key.Substring(0, key.Length - suffix.Length);
            }

            return null;
        }

        #endregion

        #region Private-Methods

        private static void CheckLocale(
            string code,
            IReadOnlyDictionary<string, string> map,
            IReadOnlyDictionary<string, string> english,
            HashSet<string> singular,
            Dictionary<string, List<string>> pluralForms,
            List<string> problems)
        {
            foreach (string key in singular)
            {
                if (!map.TryGetValue(key, out string? value))
                {
                    problems.Add(code + ": missing " + key + ".");
                    continue;
                }

                CheckValue(code, key, value, english[key], false, problems);
            }

            IReadOnlyList<PluralCategory> categories = PluralRules.CategoriesFor(code);
            foreach (KeyValuePair<string, List<string>> plural in pluralForms)
            {
                List<int> expected = Union(plural.Value, english);
                foreach (PluralCategory category in categories)
                {
                    string key = plural.Key + PluralRules.Suffix(category);
                    if (!map.TryGetValue(key, out string? value))
                    {
                        problems.Add(code + ": missing plural form " + key + ".");
                        continue;
                    }

                    bool mayDropCount = category == PluralCategory.Zero || category == PluralCategory.One || category == PluralCategory.Two;
                    CheckValue(code, key, value, english.TryGetValue(key, out string? source) ? source : english[plural.Key + "_other"], mayDropCount, problems);
                    List<int> actual = Placeholders(value);
                    foreach (int index in actual)
                    {
                        if (!expected.Contains(index)) problems.Add(code + ": " + key + " uses {" + index + "}, which English does not.");
                    }
                }
            }

            foreach (string key in map.Keys)
            {
                string? baseKey = PluralBase(key);
                bool known = baseKey != null && pluralForms.ContainsKey(baseKey)
                    ? ContainsCategory(categories, key.Substring(baseKey.Length))
                    : singular.Contains(key);
                if (!known) problems.Add(code + ": " + key + " is not an English key or a plural form this language uses (orphan).");
            }
        }

        private static void CheckValue(string code, string key, string value, string source, bool mayDropCount, List<string> problems)
        {
            if (String.IsNullOrWhiteSpace(value))
            {
                problems.Add(code + ": " + key + " is empty.");
                return;
            }

            if (value.IndexOf((char)0x2014) >= 0) problems.Add(code + ": " + key + " contains an em-dash.");
            List<int> expected = Placeholders(source);
            List<int> actual = Placeholders(value);
            foreach (int index in expected)
            {
                if (!actual.Contains(index) && !(mayDropCount && index == 0)) problems.Add(code + ": " + key + " lacks {" + index + "}.");
            }

            foreach (int index in actual)
            {
                if (!expected.Contains(index)) problems.Add(code + ": " + key + " has {" + index + "}, which English does not.");
            }

            if (expected.Count > 0)
            {
                object[] args = new object[expected[expected.Count - 1] + 1];
                for (int i = 0; i < args.Length; i++) args[i] = i;
                try
                {
                    String.Format(CultureInfo.InvariantCulture, value, args);
                }
                catch (FormatException)
                {
                    problems.Add(code + ": " + key + " is not a valid format string (write a literal brace as {{ or }}).");
                }
            }
        }

        private static List<int> Union(List<string> keys, IReadOnlyDictionary<string, string> english)
        {
            SortedSet<int> all = new SortedSet<int>();
            foreach (string key in keys)
            {
                foreach (int index in Placeholders(english[key])) all.Add(index);
            }

            return new List<int>(all);
        }

        private static bool ContainsCategory(IReadOnlyList<PluralCategory> categories, string suffix)
        {
            foreach (PluralCategory category in categories)
            {
                if (PluralRules.Suffix(category) == suffix) return true;
            }

            return false;
        }

        #endregion
    }
}
