namespace Mux.Desktop.I18n
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Mux.Localization;

    /// <summary>
    /// The desktop's localization service over the shared catalog (<see cref="TextCatalog"/>): resolves keys for the
    /// active locale, falls back to English, then to the key itself. Switching the locale also switches the process
    /// translator (<see cref="Loc"/>) so shared code renders in the same language.
    /// </summary>
    /// <remarks>
    /// Thread safety: intended to be used from the UI thread. <see cref="SetActiveLocale"/> mutates the
    /// active locale and raises <see cref="CultureChanged"/> synchronously.
    /// </remarks>
    public sealed class LocalizationService : ILocalizationService
    {
        /// <summary>
        /// Environment variable that, when <c>1</c>, adds the <c>qps-ploc</c> and <c>qps-rtl</c> pseudo-locales to
        /// <see cref="SupportedLocales"/> for layout testing.
        /// </summary>
        public const string PseudoLocalesVariable = "MUX_PSEUDO_LOCALES";

        private readonly IReadOnlyList<LocaleInfo> _SupportedLocales;
        private Translator _Translator;

        /// <summary>
        /// Instantiate the service in English.
        /// </summary>
        public LocalizationService()
        {
            _SupportedLocales = String.Equals(Environment.GetEnvironmentVariable(PseudoLocalesVariable), "1", StringComparison.Ordinal)
                ? LocaleRegistry.All
                : LocaleRegistry.Product;
            _Translator = new Translator(LocaleRegistry.SourceLocaleCode);
        }

        /// <inheritdoc />
        public event EventHandler? CultureChanged;

        /// <inheritdoc />
        public string CurrentLocale
        {
            get => _Translator.Locale.Code;
        }

        /// <inheritdoc />
        public bool IsRightToLeft
        {
            get => _Translator.IsRightToLeft;
        }

        /// <inheritdoc />
        public IReadOnlyList<LocaleInfo> SupportedLocales
        {
            get => _SupportedLocales;
        }

        /// <inheritdoc />
        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            return _Translator.T(key);
        }

        /// <inheritdoc />
        public void SetActiveLocale(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                return;
            }

            LocaleInfo? match = LocaleRegistry.Find(code);
            if (match == null || string.Equals(match.Code, _Translator.Locale.Code, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _Translator = Loc.SetLocale(match.Code);
            try
            {
                CultureInfo.CurrentCulture = _Translator.Culture;
                CultureInfo.CurrentUICulture = _Translator.Culture;
            }
            catch (CultureNotFoundException)
            {
                // Keep the previous culture if the platform does not recognize the code; strings still switch.
            }

            CultureChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
