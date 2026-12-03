namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Touchstone.Core;

    /// <summary>
    /// Every suite in Test.Shared runs (ENDPOINT_SYNC_PLAN.md task P5.3, audit row BTA-3): each static class with a
    /// public parameterless <c>Create()</c> returning a <see cref="TestSuiteDescriptor"/> is registered in
    /// <see cref="MuxSuites.All"/> exactly once, and suite and case identifiers use letters, digits, <c>_</c>, and
    /// <c>-</c> only.
    /// </summary>
    public static class SuiteRegistrationSuite
    {
        private const string SuiteId = "SuiteRegistration";

        private static readonly Regex _Identifier = new Regex("^[A-Za-z0-9_-]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// Builds the suite registration suite.
        /// </summary>
        /// <returns>The suite descriptor.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Every Test.Shared suite is registered in MuxSuites.All", new List<TestCaseDescriptor>
            {
                Case("EverySuiteClassRegistered", "Every suite class in Test.Shared is listed in MuxSuites.All", () =>
                {
                    Dictionary<string, string> discovered = DiscoverSuites();
                    List<string> registered = MuxSuites.All.Select((TestSuiteDescriptor suite) => suite.SuiteId).ToList();
                    List<string> missing = FindUnregistered(discovered, registered);
                    MuxAssert.IsTrue(discovered.Count > 100, "discovered the suite classes (" + discovered.Count + ")");
                    MuxAssert.IsTrue(missing.Count == 0, "suite classes not registered in MuxSuites.All: " + string.Join(", ", missing));
                }),

                Case("NoSuiteRegisteredTwice", "No suite id appears twice in MuxSuites.All", () =>
                {
                    List<string> duplicates = MuxSuites.All
                        .GroupBy((TestSuiteDescriptor suite) => suite.SuiteId, StringComparer.Ordinal)
                        .Where((IGrouping<string, TestSuiteDescriptor> group) => group.Count() > 1)
                        .Select((IGrouping<string, TestSuiteDescriptor> group) => group.Key)
                        .ToList();
                    MuxAssert.IsTrue(duplicates.Count == 0, "suites registered more than once: " + string.Join(", ", duplicates));
                }),

                Case("NoRegisteredSuiteWithoutClass", "Every registered suite id comes from a discovered suite class", () =>
                {
                    Dictionary<string, string> discovered = DiscoverSuites();
                    List<string> orphans = MuxSuites.All
                        .Select((TestSuiteDescriptor suite) => suite.SuiteId)
                        .Where((string id) => !discovered.ContainsKey(id))
                        .ToList();
                    MuxAssert.IsTrue(orphans.Count == 0, "registered suites with no discoverable Create(): " + string.Join(", ", orphans));
                }),

                Case("IdentifiersUseAllowedCharacters", "Suite and case ids use letters, digits, underscore, and hyphen only, and test ids are unique", () =>
                {
                    List<string> bad = new List<string>();
                    HashSet<string> testIds = new HashSet<string>(StringComparer.Ordinal);
                    List<string> duplicateTests = new List<string>();
                    foreach (TestSuiteDescriptor suite in MuxSuites.All)
                    {
                        if (!_Identifier.IsMatch(suite.SuiteId)) bad.Add("suite '" + suite.SuiteId + "'");
                        foreach (TestCaseDescriptor testCase in suite.Cases)
                        {
                            if (!_Identifier.IsMatch(testCase.CaseId)) bad.Add("case '" + testCase.TestId + "'");
                            if (!string.Equals(testCase.SuiteId, suite.SuiteId, StringComparison.Ordinal)) bad.Add("case '" + testCase.TestId + "' declares suite '" + testCase.SuiteId + "' inside '" + suite.SuiteId + "'");
                            if (!testIds.Add(testCase.TestId)) duplicateTests.Add(testCase.TestId);
                        }
                    }

                    MuxAssert.IsTrue(bad.Count == 0, "invalid identifiers: " + string.Join("; ", bad));
                    MuxAssert.IsTrue(duplicateTests.Count == 0, "duplicate test ids: " + string.Join(", ", duplicateTests));
                }),

                Case("UnregisteredSuiteIsReported", "The check names a suite class that is missing from the registered list", () =>
                {
                    Dictionary<string, string> discovered = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["Alpha"] = "Test.Shared.Suites.AlphaSuite",
                        ["Beta"] = "Test.Shared.Suites.BetaSuite"
                    };
                    List<string> missing = FindUnregistered(discovered, new List<string> { "Alpha" });
                    MuxAssert.AreEqual(1, missing.Count, "one missing");
                    MuxAssert.Contains("BetaSuite", missing[0], "names the class");
                    MuxAssert.AreEqual(0, FindUnregistered(discovered, new List<string> { "Beta", "Alpha" }).Count, "all registered");
                })
            });
        }

        private static TestCaseDescriptor Case(string caseId, string displayName, Action body)
        {
            return new TestCaseDescriptor(SuiteId, caseId, displayName, (CancellationToken ct) =>
            {
                body();
                return Task.CompletedTask;
            });
        }

        // Suite id to declaring class, for every static class in this assembly with a public static parameterless
        // Create() that returns a TestSuiteDescriptor. Two classes producing the same id fail here.
        private static Dictionary<string, string> DiscoverSuites()
        {
            Dictionary<string, string> suites = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Type type in typeof(MuxSuites).Assembly.GetTypes())
            {
                if (!type.IsClass || !type.IsAbstract || !type.IsSealed) continue;
                MethodInfo? create = type.GetMethod("Create", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (create == null || create.ReturnType != typeof(TestSuiteDescriptor)) continue;
                TestSuiteDescriptor? descriptor = create.Invoke(null, null) as TestSuiteDescriptor;
                MuxAssert.IsNotNull(descriptor, type.FullName + ".Create() returned a descriptor");
                string id = descriptor!.SuiteId;
                if (suites.TryGetValue(id, out string? existing))
                {
                    MuxAssert.Fail("suite id '" + id + "' is produced by both " + existing + " and " + type.FullName);
                }

                suites[id] = type.FullName ?? type.Name;
            }

            return suites;
        }

        private static List<string> FindUnregistered(Dictionary<string, string> discovered, List<string> registered)
        {
            HashSet<string> listed = new HashSet<string>(registered, StringComparer.Ordinal);
            return discovered
                .Where((KeyValuePair<string, string> entry) => !listed.Contains(entry.Key))
                .Select((KeyValuePair<string, string> entry) => entry.Value + " (suite '" + entry.Key + "')")
                .OrderBy((string entry) => entry, StringComparer.Ordinal)
                .ToList();
        }
    }
}
