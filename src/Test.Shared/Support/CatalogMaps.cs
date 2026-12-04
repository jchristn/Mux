namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using Mux.Localization;

    /// <summary>
    /// Copies of the shared string catalog per product locale (<see cref="TextCatalog"/>), shaped the way the old
    /// generated desktop catalogs were, for suites that compare keys across locales.
    /// </summary>
    public static class CatalogMaps
    {
        #region Public-Members

        /// <summary>
        /// The product locale codes, English first.
        /// </summary>
        public static IReadOnlyList<string> Locales
        {
            get
            {
                List<string> codes = new List<string>();
                foreach (LocaleInfo locale in LocaleRegistry.Product) codes.Add(locale.Code);
                return codes;
            }
        }

        /// <summary>
        /// The locales the retired dashboard page ships packs for: the product locales without Japanese.
        /// </summary>
        public static IReadOnlyList<string> DashboardPageLocales
        {
            get
            {
                List<string> codes = new List<string>(Locales);
                codes.Remove("ja");
                return codes;
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Every product locale's merged map (key to value), keyed by locale code.
        /// </summary>
        /// <returns>A new dictionary of new maps.</returns>
        public static Dictionary<string, Dictionary<string, string>> Build()
        {
            Dictionary<string, Dictionary<string, string>> all = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string code in Locales)
            {
                all[code] = new Dictionary<string, string>(TextCatalog.ForLocale(code), StringComparer.Ordinal);
            }

            return all;
        }

        #endregion
    }
}
