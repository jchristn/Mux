namespace Test.Shared.Suites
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
    /// The shared <c>Mux.Localization</c> library (ENDPOINT_SYNC_PLAN.md task P4.2): the embedded catalogs are complete
    /// and valid in every product locale, CLDR plural selection, locale resolution from settings, environment, and the
    /// operating system, <c>Accept-Language</c> parsing, and the two pseudo-locales.
    /// </summary>
    public static class LocalizationLibrarySuite
    {
        private const string SuiteId = "LocalizationLibrary";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Mux.Localization library", new List<TestCaseDescriptor>
            {
                Case("CatalogsValid", "Every product locale has every English key with matching placeholders and CLDR plural forms", () =>
                {
                    Dictionary<string, IReadOnlyDictionary<string, string>> maps = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
                    foreach (LocaleInfo locale in LocaleRegistry.Product) maps[locale.Code] = TextCatalog.ForLocale(locale.Code);
                    List<string> problems = CatalogValidator.Validate(maps);
                    MuxAssert.AreEqual(0, problems.Count, "catalog problems: " + String.Join("; ", problems.Take(10)));
                }),

                Case("ProductLocales", "Twelve product locales plus the two pseudo-locales, matching Mux Cloud", () =>
                {
                    string codes = String.Join(",", LocaleRegistry.Product.Select(l => l.Code));
                    MuxAssert.AreEqual("en,es,pt,fr,it,de,zh,ar,ru,ms,hi,ja", codes, "product locales");
                    MuxAssert.IsTrue(LocaleRegistry.Find("qps-ploc")!.IsPseudo, "qps-ploc is pseudo");
                    MuxAssert.IsTrue(LocaleRegistry.Find("ar")!.IsRightToLeft, "Arabic is right to left");
                    MuxAssert.IsTrue(LocaleRegistry.Find("qps-rtl")!.IsRightToLeft, "qps-rtl is right to left");
                }),

                Case("PluralCategories", "Plural selection follows CLDR for English, Russian, Arabic, French, and Japanese", () =>
                {
                    MuxAssert.AreEqual(PluralCategory.One, PluralRules.Select("en", 1), "en 1");
                    MuxAssert.AreEqual(PluralCategory.Other, PluralRules.Select("en", 0), "en 0");
                    MuxAssert.AreEqual(PluralCategory.Few, PluralRules.Select("ru", 3), "ru 3");
                    MuxAssert.AreEqual(PluralCategory.Many, PluralRules.Select("ru", 11), "ru 11");
                    MuxAssert.AreEqual(PluralCategory.One, PluralRules.Select("ru", 21), "ru 21");
                    MuxAssert.AreEqual(PluralCategory.Zero, PluralRules.Select("ar", 0), "ar 0");
                    MuxAssert.AreEqual(PluralCategory.Two, PluralRules.Select("ar", 2), "ar 2");
                    MuxAssert.AreEqual(PluralCategory.Few, PluralRules.Select("ar", 105), "ar 105");
                    MuxAssert.AreEqual(PluralCategory.Many, PluralRules.Select("ar", 11), "ar 11");
                    MuxAssert.AreEqual(PluralCategory.One, PluralRules.Select("fr", 0), "fr 0");
                    MuxAssert.AreEqual(PluralCategory.Other, PluralRules.Select("ja", 1), "ja 1");
                }),

                Case("PluralFormatting", "Plural keys pick the form and format the count; extra arguments follow", () =>
                {
                    Translator english = new Translator("en");
                    MuxAssert.AreEqual(
                        "This project ships 1 skill with runnable commands. It stays blocked until you decide: /trust all, /trust playbooks, or /trust ignore.",
                        english.Plural("tui.notice.projectSkillsBlocked", 1), "singular");
                    MuxAssert.Contains("ships 1,200 skills", english.Plural("tui.notice.projectSkillsBlocked", 1200), "plural with grouping");
                    MuxAssert.AreEqual("Project instructions: AGENTS.md (2 more skipped: over projectInstructionsMaxBytes)",
                        english.Plural("tui.notice.projectInstructionsSkipped", 2, "AGENTS.md"), "extra argument");
                    Translator russian = new Translator("ru");
                    MuxAssert.IsFalse(russian.Plural("common.relative.minutesAgo", 5).Contains("{", StringComparison.Ordinal), "ru many form filled");
                }),

                Case("Resolution", "MUX_LOCALE beats the setting, which beats LC_ALL, LC_MESSAGES, LANG, and the OS culture", () =>
                {
                    Dictionary<string, string?> env = new Dictionary<string, string?>(StringComparer.Ordinal);
                    Func<string, string?> lookup = (string name) => env.TryGetValue(name, out string? value) ? value : null;
                    CultureInfo japanese = CultureInfo.GetCultureInfo("ja-JP");
                    MuxAssert.AreEqual("ja", LocaleResolver.Resolve(null, lookup, japanese), "OS culture");
                    env["LANG"] = "pt_BR.UTF-8";
                    MuxAssert.AreEqual("pt", LocaleResolver.Resolve(null, lookup, japanese), "LANG with encoding");
                    env["LC_ALL"] = "C";
                    MuxAssert.AreEqual("en", LocaleResolver.Resolve(null, lookup, japanese), "C means English");
                    MuxAssert.AreEqual("de", LocaleResolver.Resolve("de", lookup, japanese), "setting beats the environment");
                    env["MUX_LOCALE"] = "fr";
                    MuxAssert.AreEqual("fr", LocaleResolver.Resolve("de", lookup, japanese), "MUX_LOCALE beats the setting");
                    env["MUX_LOCALE"] = "xx";
                    env["LC_ALL"] = null;
                    MuxAssert.AreEqual("de", LocaleResolver.Resolve("de", lookup, japanese), "an unknown override is skipped");
                }),

                Case("AcceptLanguage", "Accept-Language picks the best supported language by q-value", () =>
                {
                    MuxAssert.AreEqual("de", LocaleResolver.FromAcceptLanguage("de-CH,de;q=0.9,en;q=0.8"), "regional tag");
                    MuxAssert.AreEqual("es", LocaleResolver.FromAcceptLanguage("xx;q=1, es;q=0.7, en;q=0.5"), "unknown skipped, highest q wins");
                    MuxAssert.AreEqual("zh", LocaleResolver.FromAcceptLanguage("zh-Hans-CN"), "script subtag");
                    MuxAssert.IsNull(LocaleResolver.FromAcceptLanguage("xx, yy"), "nothing supported");
                    MuxAssert.IsNull(LocaleResolver.FromAcceptLanguage(null), "absent");
                }),

                Case("PseudoLocales", "qps-ploc expands and brackets text, qps-rtl wraps it in direction marks, placeholders survive", () =>
                {
                    string expanded = new Translator("qps-ploc").T("cli.banner.tagline", "3.0.0");
                    MuxAssert.IsTrue(expanded.StartsWith("[", StringComparison.Ordinal), "bracketed");
                    MuxAssert.Contains("3.0.0", expanded, "argument filled");
                    MuxAssert.IsTrue(expanded.Length > "mux v3.0.0 - AI agent for local and remote LLMs".Length, "expanded");
                    string rtl = new Translator("qps-rtl").T("cli.banner.tagline", "3.0.0");
                    MuxAssert.AreEqual(PseudoLocalizer.RightToLeftOverride, rtl[0], "opens with RLO");
                    MuxAssert.AreEqual(PseudoLocalizer.PopDirectionalFormatting, rtl[rtl.Length - 1], "closes with PDF");
                }),

                Case("FallbackToEnglish", "A missing key falls back to English, then to the key itself; a bad format returns the template", () =>
                {
                    Translator german = new Translator("de");
                    MuxAssert.AreEqual("no.such.key", german.T("no.such.key"), "unknown key");
                    MuxAssert.IsTrue(german.Has("errors.NotFound"), "known key");
                    MuxAssert.AreEqual("Nicht gefunden.", german.T("errors.NotFound"), "German text");
                    MuxAssert.AreEqual("en", new Translator("xx-YY").Locale.Code, "unknown locale is English");
                }),

                Case("AmbientLocale", "Loc.SetLocale switches the ambient translator and raises LocaleChanged", () =>
                {
                    string previous = Loc.LocaleCode;
                    int raised = 0;
                    EventHandler handler = (object? sender, EventArgs e) => raised++;
                    Loc.LocaleChanged += handler;
                    try
                    {
                        Loc.SetLocale("fr");
                        MuxAssert.AreEqual("fr", Loc.LocaleCode, "switched");
                        MuxAssert.AreEqual("Introuvable.", Loc.T("errors.NotFound"), "French text");
                        MuxAssert.IsTrue(raised >= 1, "event raised");
                    }
                    finally
                    {
                        Loc.LocaleChanged -= handler;
                        Loc.SetLocale(previous);
                    }
                }),
            });
        }

        private static TestCaseDescriptor Case(string id, string name, Action body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, (CancellationToken ct) =>
            {
                body();
                return Task.CompletedTask;
            });
        }
    }
}
