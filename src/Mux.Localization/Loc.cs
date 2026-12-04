namespace Mux.Localization
{
    using System;
    using System.Globalization;
    using System.Threading;

    /// <summary>
    /// The process-wide translator the TUI, CLI, and desktop resolve strings through. It starts in English; a host
    /// calls <see cref="SetLocale"/> once it has read the user's setting (see <see cref="LocaleResolver"/>).
    /// Thread-safe: the current translator is swapped atomically and each translator is immutable.
    /// </summary>
    public static class Loc
    {
        #region Public-Members

        /// <summary>
        /// The current translator. Never null.
        /// </summary>
        public static Translator Current
        {
            get { return Volatile.Read(ref _Current); }
        }

        /// <summary>
        /// The current locale code, for example <c>en</c>.
        /// </summary>
        public static string LocaleCode
        {
            get { return Current.Locale.Code; }
        }

        /// <summary>
        /// The current culture, for numbers and dates.
        /// </summary>
        public static CultureInfo Culture
        {
            get { return Current.Culture; }
        }

        /// <summary>
        /// Raised after <see cref="SetLocale"/> changes the locale, on the calling thread.
        /// </summary>
        public static event EventHandler? LocaleChanged;

        #endregion

        #region Private-Members

        private static Translator _Current = new Translator(LocaleRegistry.SourceLocaleCode);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Switch the current locale.
        /// </summary>
        /// <param name="localeCode">A supported code or a tag <see cref="LocaleRegistry.Match"/> accepts. Anything
        /// unsupported selects English.</param>
        /// <returns>The translator now current.</returns>
        public static Translator SetLocale(string? localeCode)
        {
            Translator next = new Translator(localeCode);
            Translator previous = Interlocked.Exchange(ref _Current, next);
            if (!String.Equals(previous.Locale.Code, next.Locale.Code, StringComparison.Ordinal))
            {
                LocaleChanged?.Invoke(null, EventArgs.Empty);
            }

            return next;
        }

        /// <summary>
        /// Resolve a key with no placeholders in the current locale.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>The localized value, the English value, or the key.</returns>
        public static string T(string key)
        {
            return Current.T(key);
        }

        /// <summary>
        /// Resolve a key and fill its positional placeholders in the current locale.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <param name="args">The placeholder values, in order.</param>
        /// <returns>The formatted value.</returns>
        public static string T(string key, params object?[] args)
        {
            return Current.T(key, args);
        }

        /// <summary>
        /// Resolve a plural key for a count in the current locale; <c>{0}</c> is the formatted count.
        /// </summary>
        /// <param name="key">The base key, without a suffix.</param>
        /// <param name="count">The count that selects the form.</param>
        /// <param name="args">Further placeholder values for <c>{1}</c> onwards.</param>
        /// <returns>The formatted value.</returns>
        public static string Plural(string key, long count, params object?[] args)
        {
            return Current.Plural(key, count, args);
        }

        #endregion
    }
}
