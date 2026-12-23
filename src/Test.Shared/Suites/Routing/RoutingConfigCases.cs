namespace Test.Shared.Suites.Routing
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using Mux.Cli.Commands;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Cases for routing.json: JSON shape, validation, warnings, the store, and profile selection by flag, by command,
    /// and by <c>activeProfile</c>.
    /// </summary>
    public static class RoutingConfigCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("JsonShape", "routing.json reads camelCase, drops unset conditions on write, and round-trips", () =>
            {
                string json = "{ \"activeProfile\": \"frugal\", \"profiles\": [ { \"name\": \"frugal\", \"rules\": [ { \"name\": \"c\", \"when\": { \"callKind\": \"Compaction\", \"contextAbovePercent\": 80 }, \"endpoint\": \"haiku\" }, { \"endpoint\": \"sonnet\" } ] } ] }";
                RoutingConfig config = JsonSerializer.Deserialize<RoutingConfig>(json)!;
                MuxAssert.AreEqual("frugal", config.ActiveProfile, "active");
                MuxAssert.AreEqual("compaction", config.Profiles[0].Rules[0].When!.CallKind, "lowercased");
                MuxAssert.AreEqual(80, config.Profiles[0].Rules[0].When!.ContextAbovePercent, "percent");
                MuxAssert.IsTrue(config.Profiles[0].Rules[1].IsCatchAll, "catch-all");
                string written = JsonSerializer.Serialize(config);
                MuxAssert.DoesNotContain("\"mode\"", written, "unset mode omitted");
                MuxAssert.DoesNotContain("\"when\":null", written, "null when omitted");
                RoutingConfig again = JsonSerializer.Deserialize<RoutingConfig>(written)!;
                MuxAssert.AreEqual("haiku", again.Profiles[0].Rules[0].Endpoint, "round trip");
                MuxAssert.IsNotNull(config.Find("FRUGAL"), "find ignores case");
                MuxAssert.IsNull(config.Find(null), "find null");
            });
            add("ValidatorErrors", "Invalid modes, call kinds, globs, names, endpoints, and active profiles are errors", () =>
            {
                RoutingConfig config = new RoutingConfig
                {
                    ActiveProfile = "missing",
                    Profiles = new List<RoutingProfile>
                    {
                        RoutingTestSupport.Profile("a", RoutingTestSupport.Rule("", null), RoutingTestSupport.Rule("x", new RoutingCondition { Mode = "fast" }), RoutingTestSupport.Rule("x", new RoutingCondition { CallKind = "chat" })),
                        RoutingTestSupport.Profile("A"),
                        RoutingTestSupport.Profile("")
                    }
                };
                string errors = String.Join("\n", RoutingValidator.Validate(config));
                MuxAssert.Contains("'endpoint' is required", errors, "endpoint");
                MuxAssert.Contains("'mode' must be plan or normal", errors, "mode");
                MuxAssert.Contains("'callKind' must be one of", errors, "call kind");
                MuxAssert.Contains("used twice", errors, "duplicate name");
                MuxAssert.Contains("'name' is required", errors, "name");
                MuxAssert.Contains("activeProfile 'missing'", errors, "active profile");
                MuxAssert.AreEqual(0, RoutingValidator.Validate(new RoutingConfig()).Count, "empty is valid");
                MuxAssert.AreEqual(1, RoutingValidator.Validate(null).Count, "null is an error");
            });
            add("ValidatorWarnings", "Unreachable rules, unknown endpoints, and missing catch-alls are warnings", () =>
            {
                RoutingConfig config = new RoutingConfig { Profiles = new List<RoutingProfile>
                {
                    RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("sonnet"), RoutingTestSupport.Rule("haiku", new RoutingCondition { Mode = "plan" })),
                    RoutingTestSupport.Profile("q", RoutingTestSupport.Rule("ghost", new RoutingCondition { Mode = "plan" }))
                } };
                string warnings = String.Join("\n", RoutingValidator.Warnings(config, new[] { "sonnet", "haiku" }));
                MuxAssert.Contains("never reached", warnings, "after a catch-all");
                MuxAssert.Contains("'ghost', which is not configured", warnings, "unknown endpoint");
                MuxAssert.Contains("profile 'q' has no catch-all", warnings, "no catch-all");
                MuxAssert.AreEqual(0, RoutingValidator.Validate(config).Count, "warnings are not errors");
            });
            add("StoreRoundTrip", "RoutingStore writes routing.json atomically, reads it back, and refuses invalid input", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux-routing-store-" + Guid.NewGuid().ToString("N"));
                try
                {
                    RoutingStore store = new RoutingStore(dir);
                    MuxAssert.AreEqual(0, store.Load().Profiles.Count, "missing file is empty");
                    store.Save(new RoutingConfig { ActiveProfile = "p", Profiles = new List<RoutingProfile> { RoutingTestSupport.Profile("p", RoutingTestSupport.Rule("haiku")) } });
                    MuxAssert.IsTrue(File.Exists(Path.Combine(dir, "routing.json")), "file written");
                    MuxAssert.AreEqual("p", store.Load().ActiveProfile, "read back");
                    MuxAssert.Throws<ArgumentException>(() => store.Save(new RoutingConfig { ActiveProfile = "nope" }), "invalid refused");
                    MuxAssert.AreEqual("p", store.Load().ActiveProfile, "nothing written on refusal");
                    MuxAssert.IsNull(store.SetActive("off").ActiveProfile, "/routing off");
                    MuxAssert.AreEqual("p", store.SetActive("P").ActiveProfile, "/routing p, case ignored");
                    MuxAssert.Throws<ArgumentException>(() => store.SetActive("ghost"), "unknown profile");
                    File.WriteAllText(store.FilePath, "{ not json");
                    MuxAssert.Throws<ConfigFileJsonException>(() => store.Load(), "broken file throws on Load");
                    MuxAssert.AreEqual(0, store.LoadOrEmpty().Profiles.Count, "LoadOrEmpty tolerates it");
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch (IOException) { }
                }
            });
            add("ProfileByActiveFlagAndOff", "RoutingRuntime.Load picks activeProfile, a --routing override, or off, and rejects unknown names", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux-routing-rt-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(dir);
                    new RoutingStore(dir).Save(new RoutingConfig { ActiveProfile = "a", Profiles = new List<RoutingProfile> { RoutingTestSupport.Profile("a", RoutingTestSupport.Rule("x")), RoutingTestSupport.Profile("b", RoutingTestSupport.Rule("y")) } });
                    MuxAssert.AreEqual("a", RoutingRuntime.Load(null, null, dir).ProfileName, "activeProfile");
                    MuxAssert.AreEqual("b", RoutingRuntime.Load(null, "B", dir).ProfileName, "--routing override");
                    MuxAssert.IsNull(RoutingRuntime.Load(null, "off", dir).ProfileName, "--routing off");
                    ArgumentException ex = MuxAssert.Throws<ArgumentException>(() => RoutingRuntime.Load(null, "zzz", dir), "unknown");
                    MuxAssert.Contains("known profiles: a, b", ex.Message, "lists the profiles");
                    InvalidOperationException cli = MuxAssert.Throws<InvalidOperationException>(() => CommandRuntimeResolver.ResolveRouting(new MuxSettings(), "zzz", dir), "CLI turns it into a usage error");
                    MuxAssert.Contains("zzz", cli.Message, "names it");
                    File.WriteAllText(Path.Combine(dir, "routing.json"), "{ broken");
                    RoutingRuntime broken = RoutingRuntime.Load(null, null, dir);
                    MuxAssert.IsNull(broken.ProfileName, "broken file turns routing off");
                    MuxAssert.Contains("routing.json could not be read", String.Join(" ", broken.Notices), "with a notice");
                    MuxAssert.IsFalse(RoutingRuntime.None().Active, "None is inactive");
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch (IOException) { }
                }
            });
            add("RoutingFlagParses", "--routing <name> is parsed for print, the interactive shell, and the other run commands", () =>
            {
                PrintSettings print = CliArgumentParser.ParsePrint(new[] { "--routing", "frugal", "hello" });
                MuxAssert.AreEqual("frugal", print.Routing, "print --routing");
                PrintSettings inline = CliArgumentParser.ParsePrint(new[] { "--routing=off", "hello" });
                MuxAssert.AreEqual("off", inline.Routing, "inline value");
                InteractiveSettings interactive = CliArgumentParser.ParseInteractive(new[] { "--routing", "night" });
                MuxAssert.AreEqual("night", interactive.Routing, "interactive --routing");
            });
            add("RuntimeLoadsSpendSourceOnlyWhenNeeded", "Pricing and usage reads load only when a cap or a spend rule needs them", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux-routing-need-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(dir);
                    MuxAssert.IsNull(RoutingRuntime.Load(new MuxSettings(), null, dir).DailySpend, "nothing needed");
                    MuxSettings capped = new MuxSettings();
                    capped.Limits.MaxDailyUsd = 3;
                    RoutingRuntime withCap = RoutingRuntime.Load(capped, null, dir);
                    MuxAssert.IsNotNull(withCap.DailySpend, "daily cap needs today's spend");
                    MuxAssert.IsNotNull(withCap.Pricing, "and pricing");
                    MuxAssert.IsTrue(withCap.Active, "active with a cap");
                    new RoutingStore(dir).Save(new RoutingConfig { ActiveProfile = "s", Profiles = new List<RoutingProfile> { RoutingTestSupport.Profile("s", RoutingTestSupport.Rule("x", new RoutingCondition { SpendTodayAboveUsd = 2 })) } });
                    MuxAssert.IsNotNull(RoutingRuntime.Load(new MuxSettings(), null, dir).DailySpend, "spend rule needs today's spend");
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch (IOException) { }
                }
            });
        }

        #endregion
    }
}
