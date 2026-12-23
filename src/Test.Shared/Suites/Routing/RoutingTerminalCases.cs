namespace Test.Shared.Suites.Routing
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Mux.Cli.App;
    using Mux.Cli.Rendering;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Terminal cases: the <c>/routing</c> command (list, select, off, unknown), the per-turn reload with the launch
    /// profile, and the transcript lines for routing and spend events.
    /// </summary>
    public static class RoutingTerminalCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("SlashRoutingListSelectOff", "/routing lists profiles and rules, selects a profile, and turns routing off, saving routing.json", () => WithConfig((string dir) =>
            {
                RoutingStore store = new RoutingStore(dir);
                store.Save(new RoutingConfig { Profiles = new List<RoutingProfile> { RoutingTestSupport.Profile("frugal", RoutingTestSupport.Rule("haiku", new RoutingCondition { CallKind = "compaction" }, "cheap compaction"), RoutingTestSupport.Rule("sonnet")) } });
                MuxSettings settings = new MuxSettings();
                settings.Limits.MaxRunUsd = 2;
                RecordingTuiShell shell = new RecordingTuiShell();
                TuiRoutingCommands commands = new TuiRoutingCommands(shell, () => store, () => settings);

                commands.Handle(string.Empty);
                string listed = String.Join("\n", shell.Notices);
                MuxAssert.Contains("frugal", listed, "profile listed");
                MuxAssert.Contains("frugal (rules: 2)", listed, "profile line shows its rule count");
                MuxAssert.Contains("cheap compaction", listed, "rule label");
                MuxAssert.Contains("callKind=compaction", listed, "conditions");
                MuxAssert.Contains("$2.00", listed, "run cap shown");

                shell.Notices.Clear();
                commands.Handle("FRUGAL");
                MuxAssert.AreEqual("frugal", store.Load().ActiveProfile, "saved");
                MuxAssert.AreEqual("frugal", TuiRoutingSession.ActiveProfile, "session follows");
                MuxAssert.IsTrue(TuiRoutingSession.Visible, "sidebar rows on");
                MuxAssert.IsTrue(shell.SidebarRefreshes > 0, "sidebar refreshed");

                commands.Handle("ghost");
                MuxAssert.Contains("ghost", shell.Notices[shell.Notices.Count - 1], "unknown named");
                MuxAssert.AreEqual("frugal", store.Load().ActiveProfile, "unchanged");

                commands.Handle("off");
                MuxAssert.IsNull(store.Load().ActiveProfile, "off saved");
                MuxAssert.IsNull(TuiRoutingSession.ActiveProfile, "session off");
                commands.Handle("a b");
                MuxAssert.Contains("/routing", shell.Notices[shell.Notices.Count - 1], "usage");
            }));
            add("LaunchProfileWinsUntilRoutingCommand", "--routing picks the profile for each turn until /routing changes it; a deleted launch profile falls back", () => WithConfig((string dir) =>
            {
                RoutingStore store = new RoutingStore(dir);
                store.Save(new RoutingConfig { ActiveProfile = "a", Profiles = new List<RoutingProfile> { RoutingTestSupport.Profile("a", RoutingTestSupport.Rule("x")), RoutingTestSupport.Profile("b", RoutingTestSupport.Rule("y")) } });
                TuiRoutingSession.LaunchProfile = "b";
                MuxAssert.AreEqual("b", TuiRoutingSession.ForTurn(new MuxSettings(), dir).ProfileName, "launch profile");
                store.Save(new RoutingConfig { ActiveProfile = "a", Profiles = new List<RoutingProfile> { RoutingTestSupport.Profile("a", RoutingTestSupport.Rule("x")) } });
                MuxAssert.AreEqual("a", TuiRoutingSession.ForTurn(new MuxSettings(), dir).ProfileName, "deleted launch profile falls back");
                MuxAssert.IsNull(TuiRoutingSession.LaunchProfile, "and is forgotten");
                new TuiRoutingCommands(new RecordingTuiShell(), () => store, () => new MuxSettings()).Handle("off");
                MuxAssert.IsNull(TuiRoutingSession.ForTurn(new MuxSettings(), dir).ProfileName, "/routing off applies to the next turn");
            }));
            add("TranscriptLines", "Route notices, warnings, and unpriced models have transcript lines; ordinary spend status has none", () =>
            {
                string route = RoutingEventText.Route(new RouteSelectedEvent { Profile = "frugal", Rule = "#2", EndpointName = "haiku", Model = "claude-haiku" });
                MuxAssert.Contains("frugal", route, "profile");
                MuxAssert.Contains("rule #2", route, "an unnamed rule reads as rule #N, not rule rule N");
                MuxAssert.Contains("haiku (claude-haiku)", route, "endpoint and model");
                MuxAssert.Contains("missing key", RoutingEventText.Route(new RouteSelectedEvent { Profile = "p", Rule = "r", EndpointName = "e", Model = "m", Warning = "missing key" }), "warning appended");
                MuxAssert.IsNull(RoutingEventText.Spend(new SpendStatusEvent { RunUsd = 1 }), "no line for totals");
                MuxAssert.Contains("mystery", RoutingEventText.Spend(new SpendStatusEvent { UnpricedModel = "mystery" }), "unpriced line");
                MuxAssert.AreEqual("mode=plan, spendToday>$5.00", RoutingEventText.Conditions(new RoutingCondition { Mode = "plan", SpendTodayAboveUsd = 5 }), "conditions");
                MuxAssert.AreEqual("$1.50", RoutingEventText.Cap(1.5), "cap");
            });
        }

        #endregion

        #region Private-Methods

        private static void WithConfig(Action<string> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-routing-tui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            TuiRoutingSession.Reset();
            try
            {
                using (SettingsLoader.PushConfigDirectoryOverride(dir)) body(dir);
            }
            finally
            {
                TuiRoutingSession.Reset();
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }

        #endregion
    }
}
