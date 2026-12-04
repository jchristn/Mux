namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Localization;
    using Touchstone.Core;

    /// <summary>
    /// Starts and ends every suite with the process's interface language at English and the thread cultures as they
    /// were, so a suite that switches the ambient language (<see cref="Loc.SetLocale"/>, the desktop's language
    /// picker) never changes what a later suite renders. Cases and their identifiers are untouched. Not thread safe:
    /// the runners execute suites one at a time.
    /// </summary>
    public static class LocaleIsolation
    {
        private static readonly CultureInfo _StartCulture = CultureInfo.CurrentCulture;
        private static readonly CultureInfo _StartUiCulture = CultureInfo.CurrentUICulture;

        /// <summary>
        /// Puts the interface language back to English and the thread cultures back to what they were when the test
        /// process started. The xUnit and NUnit hosts call this before every case, because they run cases without the
        /// suite hooks that <see cref="Wrap(IEnumerable{TestSuiteDescriptor})"/> installs. Not thread safe: the hosts
        /// run cases one at a time.
        /// </summary>
        public static void ResetForCase()
        {
            Reset(_StartCulture, _StartUiCulture);
        }

        /// <summary>
        /// Wrap each suite's before and after hooks. Suite ids, names, and cases are unchanged; existing hooks still run.
        /// </summary>
        /// <param name="suites">The suites. Must not be null.</param>
        /// <returns>New suite descriptors over the same cases.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="suites"/> is null.</exception>
        public static List<TestSuiteDescriptor> Wrap(IEnumerable<TestSuiteDescriptor> suites)
        {
            if (suites == null) throw new ArgumentNullException(nameof(suites));
            return suites.Select(Wrap).ToList();
        }

        private static TestSuiteDescriptor Wrap(TestSuiteDescriptor suite)
        {
            Func<CancellationToken, ValueTask>? before = suite.BeforeSuiteAsync;
            Func<CancellationToken, ValueTask>? after = suite.AfterSuiteAsync;
            CultureInfo culture = CultureInfo.CurrentCulture;
            CultureInfo uiCulture = CultureInfo.CurrentUICulture;
            return new TestSuiteDescriptor(
                suite.SuiteId,
                suite.DisplayName,
                suite.Cases,
                async (CancellationToken ct) =>
                {
                    Reset(culture, uiCulture);
                    if (before != null) await before(ct).ConfigureAwait(false);
                },
                async (CancellationToken ct) =>
                {
                    try
                    {
                        if (after != null) await after(ct).ConfigureAwait(false);
                    }
                    finally
                    {
                        Reset(culture, uiCulture);
                    }
                });
        }

        private static void Reset(CultureInfo culture, CultureInfo uiCulture)
        {
            Loc.SetLocale(LocaleRegistry.SourceLocaleCode);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
            CultureInfo.DefaultThreadCurrentCulture = null;
            CultureInfo.DefaultThreadCurrentUICulture = null;
        }
    }
}
