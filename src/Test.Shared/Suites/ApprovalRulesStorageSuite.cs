namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for where approval rules live: <c>approvalRules</c> in settings.json (the store, the
    /// normalizer, and a save and load round trip through <see cref="SettingsLoader"/>), the project settings file
    /// <c>.mux/settings.json</c> (<see cref="ProjectSettingsLoader"/>), and how the loader combines them under project
    /// trust.
    /// </summary>
    public static class ApprovalRulesStorageSuite
    {
        private const string SuiteId = "ApprovalRulesStorage";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Approval rules in settings.json and .mux/settings.json", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "SettingsLoaderRoundTrip", "approvalRules survive SettingsLoader save and load (the normalizer copies them)", (CancellationToken ct) =>
                {
                    string dir = TempDir("mux_rules_rt_");
                    try
                    {
                        using IDisposable scope = SettingsLoader.PushConfigDirectoryOverride(dir);
                        MuxSettings settings = SettingsLoader.LoadSettings();
                        settings.ApprovalRules = new List<ApprovalRule>
                        {
                            new ApprovalRule("run_process", "dotnet test *", ApprovalRuleActionEnum.Allow) { Description = "tests" },
                            new ApprovalRule("run_process", "rm -rf *", ApprovalRuleActionEnum.Deny, true)
                        };
                        SettingsLoader.SaveSettings(settings);

                        string json = File.ReadAllText(Path.Combine(dir, "settings.json"));
                        MuxAssert.Contains("\"approvalRules\"", json, "written under approvalRules");
                        MuxAssert.Contains("\"allow\"", json, "lowercase action on disk");
                        using (System.Text.Json.JsonDocument written = System.Text.Json.JsonDocument.Parse(json))
                        {
                            foreach (System.Text.Json.JsonElement rule in written.RootElement.GetProperty("approvalRules").EnumerateArray())
                            {
                                MuxAssert.IsFalse(rule.TryGetProperty("source", out System.Text.Json.JsonElement _), "source is not persisted");
                            }
                        }

                        List<ApprovalRule> loaded = SettingsLoader.LoadSettings().ApprovalRules;
                        MuxAssert.AreEqual(2, loaded.Count, "both rules loaded");
                        MuxAssert.AreEqual("dotnet test *", loaded[0].Pattern, "pattern");
                        MuxAssert.AreEqual("tests", loaded[0].Description, "description");
                        MuxAssert.AreEqual(ApprovalRuleActionEnum.Deny, loaded[1].Action, "action");
                        MuxAssert.IsTrue(loaded[1].Hard, "hard");
                        MuxAssert.AreEqual(ApprovalRuleSourceEnum.User, loaded[0].Source, "user source stamped on load");
                        MuxAssert.AreEqual(2, SettingsNormalizer.Normalize(SettingsLoader.LoadSettings()).ApprovalRules.Count, "Normalize keeps the rules");
                    }
                    finally
                    {
                        Delete(dir);
                    }

                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "SettingsFileToleratesHandEdits", "Hand-written rules: mixed-case actions, missing fields, and null entries load", (CancellationToken ct) =>
                {
                    string dir = TempDir("mux_rules_hand_");
                    try
                    {
                        File.WriteAllText(Path.Combine(dir, "settings.json"), "{\n  // comment\n  \"maxAgentIterations\": 9,\n  \"approvalRules\": [ { \"Tool\": \"grep\", \"action\": \"Allow\" }, null, \"junk\", 4, { \"action\": \"deny\", \"pattern\": \"git push*\" }, { \"tool\": \"x\", \"action\": \"dney\" }, { \"tool\": \"y\", \"action\": \"hard-deny\" }, { \"tool\": \"z\", \"action\": \"allow\", \"hard\": true } ]\n}");
                        List<ApprovalRule> rules = new ApprovalRuleStore(dir).Load();
                        MuxAssert.AreEqual(5, rules.Count, "non-object entries skipped");
                        MuxAssert.AreEqual("grep", rules[0].Tool, "case-insensitive property name");
                        MuxAssert.AreEqual(ApprovalRuleActionEnum.Allow, rules[0].Action, "case-insensitive action");
                        MuxAssert.AreEqual("*", rules[1].Tool, "missing tool is *");
                        MuxAssert.AreEqual(ApprovalRuleActionEnum.Ask, rules[2].Action, "an unknown action reads as ask, never allow");
                        MuxAssert.IsTrue(rules[3].IsHardDeny, "hard-deny action");
                        MuxAssert.IsFalse(rules[4].Hard, "hard is dropped from a non-deny rule");
                        using (IDisposable scope = SettingsLoader.PushConfigDirectoryOverride(dir))
                        {
                            MuxAssert.AreEqual(9, SettingsLoader.LoadSettings().MaxAgentIterations, "the rest of the settings still load");
                        }
                    }
                    finally
                    {
                        Delete(dir);
                    }

                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "StoreSaveAppendValidate", "Store: save replaces, append skips a duplicate, invalid rules are refused without writing", async (CancellationToken ct) =>
                {
                    string dir = TempDir("mux_rules_store_");
                    try
                    {
                        File.WriteAllText(Path.Combine(dir, "settings.json"), "{ \"maxAgentIterations\": 7 }");
                        ApprovalRuleStore store = new ApprovalRuleStore(dir);
                        await store.SaveAsync(new List<ApprovalRule?> { new ApprovalRule("a", null, ApprovalRuleActionEnum.Ask) }, ct).ConfigureAwait(false);
                        MuxAssert.IsTrue(await store.AppendAsync(new ApprovalRule("b", "x", ApprovalRuleActionEnum.Allow), ct).ConfigureAwait(false), "appended");
                        MuxAssert.IsFalse(await store.AppendAsync(new ApprovalRule("b", "x", ApprovalRuleActionEnum.Allow), ct).ConfigureAwait(false), "duplicate of the last rule skipped");
                        List<ApprovalRule> rules = await store.LoadAsync(ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("a,b", string.Join(",", rules.Select(r => r.Tool)), "order kept");
                        MuxAssert.Contains("\"maxAgentIterations\": 7", File.ReadAllText(Path.Combine(dir, "settings.json")), "other settings kept");

                        ApprovalRuleValidationException ex = await MuxAssert.ThrowsAsync<ApprovalRuleValidationException>(
                            () => store.SaveAsync(new List<ApprovalRule?> { new ApprovalRule("a", "x", ApprovalRuleActionEnum.Allow, true) }, ct), "hard allow refused").ConfigureAwait(false);
                        MuxAssert.AreEqual(1, ex.Errors.Count, "one error");
                        MuxAssert.AreEqual(2, store.Load().Count, "nothing written");

                        await store.SaveAsync(new List<ApprovalRule?>(), ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(0, store.Load().Count, "empty list clears");
                    }
                    finally
                    {
                        Delete(dir);
                    }
                }),

                new TestCaseDescriptor(SuiteId, "StoreConcurrentAppends", "Store: concurrent appends are serialized and none is lost", async (CancellationToken ct) =>
                {
                    string dir = TempDir("mux_rules_conc_");
                    try
                    {
                        ApprovalRuleStore store = new ApprovalRuleStore(dir);
                        List<Task<bool>> tasks = new List<Task<bool>>();
                        for (int i = 0; i < 20; i++) tasks.Add(store.AppendAsync(new ApprovalRule("t" + i, null, ApprovalRuleActionEnum.Allow), ct));
                        await Task.WhenAll(tasks).ConfigureAwait(false);
                        MuxAssert.AreEqual(20, store.Load().Count, "all appends saved");
                    }
                    finally
                    {
                        Delete(dir);
                    }
                }),

                new TestCaseDescriptor(SuiteId, "ProjectSettingsLoader", "Project settings: found at the project root, tolerant of missing, invalid, and oversized files", (CancellationToken ct) =>
                {
                    string root = TempDir("mux_proj_");
                    try
                    {
                        Directory.CreateDirectory(Path.Combine(root, ".git"));
                        string nested = Path.Combine(root, "src", "app");
                        Directory.CreateDirectory(nested);
                        ProjectSettingsLoader loader = new ProjectSettingsLoader(r => ProjectTrustLevelEnum.Unknown);

                        ProjectSettingsSnapshot missing = loader.Load(nested);
                        MuxAssert.IsFalse(missing.Exists, "missing file");
                        MuxAssert.IsNull(missing.Error, "missing is not an error");
                        MuxAssert.AreEqual(0, missing.Settings.ApprovalRules.Count, "empty settings");
                        MuxAssert.AreEqual(Path.Combine(root, ".mux", "settings.json"), ProjectSettingsLoader.PathFor(nested), "found from a nested directory");

                        Directory.CreateDirectory(Path.Combine(root, ".mux"));
                        File.WriteAllText(Path.Combine(root, ".mux", "settings.json"), "{ \"approvalRules\": [ { \"tool\": \"run_process\", \"pattern\": \"make *\", \"action\": \"allow\" } ], \"futureGroup\": { \"x\": 1 } }");
                        ProjectSettingsSnapshot good = loader.Load(nested);
                        MuxAssert.IsTrue(good.Exists, "exists");
                        MuxAssert.IsNull(good.Error, "no error; unknown groups are ignored");
                        MuxAssert.AreEqual(1, good.Settings.ApprovalRules.Count, "rule read");
                        MuxAssert.AreEqual(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)), Path.TrimEndingDirectorySeparator(good.ProjectRoot), "project root");
                        MuxAssert.IsFalse(good.IsTrusted, "trust from the lookup");

                        File.WriteAllText(Path.Combine(root, ".mux", "settings.json"), "{ not json");
                        ProjectSettingsSnapshot bad = loader.Load(nested);
                        MuxAssert.IsNotNull(bad.Error, "invalid JSON reported");
                        MuxAssert.AreEqual(0, bad.Settings.ApprovalRules.Count, "empty settings on error");

                        File.WriteAllText(Path.Combine(root, ".mux", "settings.json"), "{ \"approvalRules\": [] }" + new string(' ', (int)ProjectSettingsLoader.MaxFileBytes + 10));
                        MuxAssert.IsNotNull(loader.Load(nested).Error, "oversized file refused");
                        MuxAssert.IsNull(loader.Load(null).Error, "null directory tolerated");
                        MuxAssert.IsTrue(new ProjectSettingsLoader(r => ProjectTrustLevelEnum.All).Load(nested).IsTrusted, "trusted when the level is all");
                    }
                    finally
                    {
                        Delete(root);
                    }

                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "ProjectTrustGatesAllowRules", "Loader: user rules first, project ask and deny always apply, project allow only when trusted", (CancellationToken ct) =>
                {
                    string root = TempDir("mux_proj_trust_");
                    try
                    {
                        Directory.CreateDirectory(Path.Combine(root, ".git"));
                        Directory.CreateDirectory(Path.Combine(root, ".mux"));
                        File.WriteAllText(Path.Combine(root, ".mux", "settings.json"), "{ \"approvalRules\": [ { \"tool\": \"run_process\", \"pattern\": \"make *\", \"action\": \"allow\" }, { \"tool\": \"run_process\", \"pattern\": \"git push*\", \"action\": \"deny\" } ] }");
                        MuxSettings user = new MuxSettings { ApprovalRules = new List<ApprovalRule> { new ApprovalRule("run_process", null, ApprovalRuleActionEnum.Allow) } };

                        ApprovalRuleLoadResult untrusted = ApprovalRuleLoader.Load(user, root, new ProjectSettingsLoader(r => ProjectTrustLevelEnum.PlaybooksOnly));
                        MuxAssert.AreEqual(2, untrusted.Rules.Count, "user rule plus project deny");
                        MuxAssert.AreEqual(1, untrusted.SkippedProjectAllowRules, "allow skipped");
                        MuxAssert.IsTrue(untrusted.Warnings.Count > 0, "warned");
                        MuxAssert.AreEqual(ApprovalRuleSourceEnum.User, untrusted.Rules.Rules[0].Source, "user first");
                        MuxAssert.AreEqual(ApprovalRuleSourceEnum.Project, untrusted.Rules.Rules[1].Source, "project after");
                        ApprovalRuleMatch? push = untrusted.Rules.Evaluate(ApprovalSubjectBuilder.Build("run_process", "{\"command\":\"git push\"}", root));
                        MuxAssert.AreEqual(ApprovalRuleActionEnum.Deny, push!.Action, "a project deny overrides a user allow (it comes later)");

                        ApprovalRuleLoadResult trusted = ApprovalRuleLoader.Load(user, root, new ProjectSettingsLoader(r => ProjectTrustLevelEnum.All));
                        MuxAssert.AreEqual(3, trusted.Rules.Count, "all rules");
                        MuxAssert.AreEqual(0, trusted.SkippedProjectAllowRules, "nothing skipped");

                        File.WriteAllText(Path.Combine(root, ".mux", "settings.json"), "{ bad");
                        ApprovalRuleLoadResult broken = ApprovalRuleLoader.Load(user, root, new ProjectSettingsLoader(r => ProjectTrustLevelEnum.All));
                        MuxAssert.AreEqual(1, broken.Rules.Count, "user rules still load");
                        MuxAssert.IsTrue(broken.Warnings.Count > 0, "error surfaced as a warning");
                        MuxAssert.AreEqual(1, ApprovalRuleLoader.Load(user, null).Rules.Count, "no working directory: user rules only");
                    }
                    finally
                    {
                        Delete(root);
                    }

                    return Task.CompletedTask;
                })
            });
        }

        private static string TempDir(string prefix)
        {
            string dir = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void Delete(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }
    }
}
