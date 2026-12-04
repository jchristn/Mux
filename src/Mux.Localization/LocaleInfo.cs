namespace Mux.Localization
{
    using System;

    /// <summary>
    /// Metadata for one supported locale: its code, display names, text direction, fallback, and whether it is a
    /// pseudo-locale used only for testing. Immutable and thread-safe.
    /// </summary>
    public sealed class LocaleInfo
    {
        #region Public-Members

        /// <summary>
        /// The locale code, for example <c>en</c>, <c>zh</c>, or <c>qps-ploc</c>. Never null or empty.
        /// </summary>
        public string Code
        {
            get { return _Code; }
        }

        /// <summary>
        /// The language name in English, for example <c>German</c>. Never null.
        /// </summary>
        public string EnglishName
        {
            get { return _EnglishName; }
        }

        /// <summary>
        /// The language name in the language itself, for example <c>Deutsch</c>. Never null.
        /// </summary>
        public string NativeName
        {
            get { return _NativeName; }
        }

        /// <summary>
        /// True when the locale is written right to left (Arabic and <c>qps-rtl</c>).
        /// </summary>
        public bool IsRightToLeft
        {
            get { return _IsRightToLeft; }
        }

        /// <summary>
        /// The locale a missing key falls back to. <c>en</c> for every locale, including English itself.
        /// </summary>
        public string FallbackCode
        {
            get { return _FallbackCode; }
        }

        /// <summary>
        /// True for the <c>qps-ploc</c> and <c>qps-rtl</c> pseudo-locales, which are generated from English and
        /// hidden from language pickers.
        /// </summary>
        public bool IsPseudo
        {
            get { return _IsPseudo; }
        }

        /// <summary>
        /// The .NET culture name used for number and date formatting, for example <c>de-DE</c>. Pseudo-locales
        /// format as English.
        /// </summary>
        public string CultureName
        {
            get { return _CultureName; }
        }

        #endregion

        #region Private-Members

        private readonly string _Code;
        private readonly string _EnglishName;
        private readonly string _NativeName;
        private readonly bool _IsRightToLeft;
        private readonly string _FallbackCode;
        private readonly bool _IsPseudo;
        private readonly string _CultureName;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate locale metadata.
        /// </summary>
        /// <param name="code">The locale code. Required.</param>
        /// <param name="englishName">The English name. Required.</param>
        /// <param name="nativeName">The native name. Required.</param>
        /// <param name="isRightToLeft">True for right-to-left scripts.</param>
        /// <param name="cultureName">The .NET culture name for formatting. Required.</param>
        /// <param name="isPseudo">True for a pseudo-locale.</param>
        /// <exception cref="ArgumentException">Thrown when a required string is null or empty.</exception>
        public LocaleInfo(string code, string englishName, string nativeName, bool isRightToLeft, string cultureName, bool isPseudo)
        {
            if (String.IsNullOrEmpty(code)) throw new ArgumentException("A locale code is required.", nameof(code));
            if (String.IsNullOrEmpty(englishName)) throw new ArgumentException("An English name is required.", nameof(englishName));
            if (String.IsNullOrEmpty(nativeName)) throw new ArgumentException("A native name is required.", nameof(nativeName));
            if (String.IsNullOrEmpty(cultureName)) throw new ArgumentException("A culture name is required.", nameof(cultureName));
            _Code = code;
            _EnglishName = englishName;
            _NativeName = nativeName;
            _IsRightToLeft = isRightToLeft;
            _CultureName = cultureName;
            _IsPseudo = isPseudo;
            _FallbackCode = LocaleRegistry.SourceLocaleCode;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The native name, so a locale renders readably in a picker.
        /// </summary>
        /// <returns>The native name.</returns>
        public override string ToString()
        {
            return _NativeName;
        }

        #endregion
    }
}
