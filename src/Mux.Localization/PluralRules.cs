namespace Mux.Localization
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// CLDR cardinal plural rules for whole-number counts in the product locales, matching what
    /// <c>Intl.PluralRules</c> returns for the same integers. Pseudo-locales use the English rules. Thread-safe.
    /// </summary>
    public static class PluralRules
    {
        #region Private-Members

        private static readonly PluralCategory[] _OneOther = { PluralCategory.One, PluralCategory.Other };
        private static readonly PluralCategory[] _OneManyOther = { PluralCategory.One, PluralCategory.Many, PluralCategory.Other };
        private static readonly PluralCategory[] _OtherOnly = { PluralCategory.Other };
        private static readonly PluralCategory[] _Russian = { PluralCategory.One, PluralCategory.Few, PluralCategory.Many, PluralCategory.Other };
        private static readonly PluralCategory[] _Arabic = { PluralCategory.Zero, PluralCategory.One, PluralCategory.Two, PluralCategory.Few, PluralCategory.Many, PluralCategory.Other };

        #endregion

        #region Public-Methods

        /// <summary>
        /// The categories a locale's catalog must carry for every plural key, in CLDR order.
        /// </summary>
        /// <param name="localeCode">A supported locale code. An unknown code uses the English rules.</param>
        /// <returns>The categories, never empty.</returns>
        public static IReadOnlyList<PluralCategory> CategoriesFor(string localeCode)
        {
            switch (Language(localeCode))
            {
                case "es":
                case "pt":
                case "fr":
                case "it":
                    return _OneManyOther;
                case "zh":
                case "ja":
                case "ms":
                    return _OtherOnly;
                case "ru":
                    return _Russian;
                case "ar":
                    return _Arabic;
                default:
                    return _OneOther;
            }
        }

        /// <summary>
        /// Select the plural category for a whole-number count.
        /// </summary>
        /// <param name="localeCode">A supported locale code. An unknown code uses the English rules.</param>
        /// <param name="count">The count. Negative counts use their magnitude.</param>
        /// <returns>The category.</returns>
        public static PluralCategory Select(string localeCode, long count)
        {
            long n = count == Int64.MinValue ? Int64.MaxValue : Math.Abs(count);
            switch (Language(localeCode))
            {
                case "es":
                case "it":
                    if (n == 1) return PluralCategory.One;
                    return IsMillions(n) ? PluralCategory.Many : PluralCategory.Other;
                case "pt":
                case "fr":
                    if (n == 0 || n == 1) return PluralCategory.One;
                    return IsMillions(n) ? PluralCategory.Many : PluralCategory.Other;
                case "hi":
                    return n == 0 || n == 1 ? PluralCategory.One : PluralCategory.Other;
                case "zh":
                case "ja":
                case "ms":
                    return PluralCategory.Other;
                case "ru":
                    return SelectRussian(n);
                case "ar":
                    return SelectArabic(n);
                default:
                    return n == 1 ? PluralCategory.One : PluralCategory.Other;
            }
        }

        /// <summary>
        /// The catalog key suffix for a category, for example <c>_one</c>.
        /// </summary>
        /// <param name="category">The category.</param>
        /// <returns>The suffix including the underscore.</returns>
        public static string Suffix(PluralCategory category)
        {
            switch (category)
            {
                case PluralCategory.Zero: return "_zero";
                case PluralCategory.One: return "_one";
                case PluralCategory.Two: return "_two";
                case PluralCategory.Few: return "_few";
                case PluralCategory.Many: return "_many";
                default: return "_other";
            }
        }

        #endregion

        #region Private-Methods

        private static string Language(string localeCode)
        {
            if (String.IsNullOrEmpty(localeCode)) return LocaleRegistry.SourceLocaleCode;
            LocaleInfo? locale = LocaleRegistry.Find(localeCode);
            if (locale == null || locale.IsPseudo) return LocaleRegistry.SourceLocaleCode;
            return locale.Code;
        }

        private static bool IsMillions(long n)
        {
            return n != 0 && n % 1000000 == 0;
        }

        private static PluralCategory SelectRussian(long n)
        {
            long mod10 = n % 10;
            long mod100 = n % 100;
            if (mod10 == 1 && mod100 != 11) return PluralCategory.One;
            if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return PluralCategory.Few;
            return PluralCategory.Many;
        }

        private static PluralCategory SelectArabic(long n)
        {
            if (n == 0) return PluralCategory.Zero;
            if (n == 1) return PluralCategory.One;
            if (n == 2) return PluralCategory.Two;
            long mod100 = n % 100;
            if (mod100 >= 3 && mod100 <= 10) return PluralCategory.Few;
            if (mod100 >= 11 && mod100 <= 99) return PluralCategory.Many;
            return PluralCategory.Other;
        }

        #endregion
    }
}
