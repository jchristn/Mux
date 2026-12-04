namespace Mux.Localization
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    /// <summary>
    /// Chooses the interface locale. Order: <c>MUX_LOCALE</c> (which overrides the setting, like every other
    /// <c>MUX_*</c> variable), the <c>locale</c> setting in <c>settings.json</c>, then <c>LC_ALL</c>,
    /// <c>LC_MESSAGES</c>, and <c>LANG</c>, then the operating system culture, then English. A value that names no
    /// supported locale is skipped. Also parses <c>Accept-Language</c> for the local server. Thread-safe.
    /// </summary>
    public static class LocaleResolver
    {
        #region Public-Members

        /// <summary>
        /// The variable that overrides the <c>locale</c> setting.
        /// </summary>
        public const string OverrideVariable = "MUX_LOCALE";

        /// <summary>
        /// The POSIX environment variables consulted after the setting, in order.
        /// </summary>
        public static IReadOnlyList<string> EnvironmentVariables
        {
            get { return _EnvironmentVariables; }
        }

        #endregion

        #region Private-Members

        private static readonly IReadOnlyList<string> _EnvironmentVariables = new List<string> { "LC_ALL", "LC_MESSAGES", "LANG" }.AsReadOnly();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Resolve the locale from the process environment and the current UI culture.
        /// </summary>
        /// <param name="configured">The <c>locale</c> setting, or null or empty when unset.</param>
        /// <returns>A supported locale code; <c>en</c> when nothing matches.</returns>
        public static string Resolve(string? configured)
        {
            return Resolve(configured, Environment.GetEnvironmentVariable, CultureInfo.CurrentUICulture);
        }

        /// <summary>
        /// Resolve the locale from explicit inputs (for tests and hosts with their own environment).
        /// </summary>
        /// <param name="configured">The <c>locale</c> setting, or null or empty when unset.</param>
        /// <param name="environment">Reads an environment variable; returns null when unset. Required.</param>
        /// <param name="systemCulture">The operating system UI culture, or null to skip it.</param>
        /// <returns>A supported locale code; <c>en</c> when nothing matches.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="environment"/> is null.</exception>
        public static string Resolve(string? configured, Func<string, string?> environment, CultureInfo? systemCulture)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            string? fromOverride = LocaleRegistry.Match(environment(OverrideVariable));
            if (fromOverride != null) return fromOverride;
            string? fromSetting = LocaleRegistry.Match(configured);
            if (fromSetting != null) return fromSetting;

            foreach (string variable in _EnvironmentVariables)
            {
                string? value = environment(variable);
                if (String.IsNullOrWhiteSpace(value)) continue;
                string trimmed = value.Trim();
                if (String.Equals(trimmed, "C", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("C.", StringComparison.OrdinalIgnoreCase)
                    || String.Equals(trimmed, "POSIX", StringComparison.OrdinalIgnoreCase))
                {
                    return LocaleRegistry.SourceLocaleCode;
                }

                // LANGUAGE-style lists ("de:en") take their first supported entry.
                foreach (string part in trimmed.Split(':'))
                {
                    string? matched = LocaleRegistry.Match(part);
                    if (matched != null) return matched;
                }
            }

            if (systemCulture != null && !String.IsNullOrEmpty(systemCulture.Name))
            {
                string? fromCulture = LocaleRegistry.Match(systemCulture.Name);
                if (fromCulture != null) return fromCulture;
            }

            return LocaleRegistry.SourceLocaleCode;
        }

        /// <summary>
        /// The best supported locale for an HTTP <c>Accept-Language</c> header, honoring quality values. Pseudo-locales
        /// match only by their exact code.
        /// </summary>
        /// <param name="header">The header value. Null or empty returns null.</param>
        /// <returns>The supported code with the highest quality, or null when none is acceptable.</returns>
        public static string? FromAcceptLanguage(string? header)
        {
            if (String.IsNullOrWhiteSpace(header)) return null;
            string? best = null;
            double bestQuality = 0.0;
            foreach (string rawEntry in header.Split(','))
            {
                string[] parts = rawEntry.Split(';');
                string tag = parts[0].Trim();
                if (tag.Length == 0 || tag == "*") continue;
                double quality = 1.0;
                for (int i = 1; i < parts.Length; i++)
                {
                    string parameter = parts[i].Trim();
                    if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                        && !Double.TryParse(parameter.Substring(2), NumberStyles.Float, CultureInfo.InvariantCulture, out quality))
                    {
                        quality = 0.0;
                    }
                }

                string? matched = LocaleRegistry.Match(tag);
                if (matched != null && quality > bestQuality)
                {
                    best = matched;
                    bestQuality = quality;
                }
            }

            return best;
        }

        #endregion
    }
}
