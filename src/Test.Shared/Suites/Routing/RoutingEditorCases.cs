namespace Test.Shared.Suites.Routing
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Desktop.Routing;
    using Mux.Desktop.ViewModels;
    using Test.Shared.Support;

    /// <summary>
    /// Routing cases for the editors: the desktop editor model (profile and rule edits, validation, the active profile
    /// following a rename and turning off on delete), the desktop transcript notices, the config watcher section, and
    /// guards that the desktop, dashboard, and VS Code surfaces are wired.
    /// </summary>
    public static class RoutingEditorCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            add("DesktopEditorProfilesAndRules", "The desktop editor adds, renames, and removes profiles and edits, moves, and removes rules in routing.json", token => RoutingTestSupport.WithTempAsync(async dir =>
            {
                RoutingEditorModel model = new RoutingEditorModel(dir);
                model.Reload();
                MuxAssert.IsNull(model.Selected, "nothing selected without profiles");
                MuxAssert.AreEqual(0, (await model.PutProfileAsync(null, " frugal ", "cheap first", token).ConfigureAwait(false)).Count, "add profile");
                MuxAssert.AreEqual("frugal", model.Selected, "new profile selected");
                await model.PutRuleAsync(null, RoutingTestSupport.Rule("haiku", new RoutingCondition { CallKind = "compaction" }), token).ConfigureAwait(false);
                await model.PutRuleAsync(null, RoutingTestSupport.Rule("sonnet"), token).ConfigureAwait(false);
                await model.MoveRuleAsync(1, -1, token).ConfigureAwait(false);
                MuxAssert.AreEqual("sonnet", model.SelectedProfile!.Rules[0].Endpoint, "moved up");
                MuxAssert.AreEqual(0, (await model.MoveRuleAsync(0, -1, token).ConfigureAwait(false)).Count, "out of range move is a no-op");
                await model.PutRuleAsync(0, RoutingTestSupport.Rule("opus", new RoutingCondition { Mode = "plan" }), token).ConfigureAwait(false);
                await model.SetActiveAsync("frugal", token).ConfigureAwait(false);
                await model.PutProfileAsync("frugal", "lean", "cheap first", token).ConfigureAwait(false);

                RoutingConfig stored = new RoutingStore(dir).Load();
                MuxAssert.AreEqual("lean", stored.ActiveProfile, "active follows the rename");
                MuxAssert.AreEqual("cheap first", stored.Profiles[0].Description, "description kept");
                MuxAssert.AreEqual("opus", stored.Profiles[0].Rules[0].Endpoint, "rule replaced");
                MuxAssert.AreEqual("haiku", stored.Profiles[0].Rules[1].Endpoint, "second rule kept");

                await model.RemoveRuleAsync(0, token).ConfigureAwait(false);
                MuxAssert.AreEqual(1, new RoutingStore(dir).Load().Profiles[0].Rules.Count, "rule removed");
                await model.RemoveSelectedProfileAsync(token).ConfigureAwait(false);
                stored = new RoutingStore(dir).Load();
                MuxAssert.AreEqual(0, stored.Profiles.Count, "profile removed");
                MuxAssert.IsNull(stored.ActiveProfile, "removing the active profile turns routing off");
            }));
            add("DesktopEditorRejectsInvalid", "The desktop editor refuses a duplicate profile and a bad rule and leaves routing.json unchanged", token => RoutingTestSupport.WithTempAsync(async dir =>
            {
                RoutingEditorModel model = new RoutingEditorModel(dir);
                model.Reload();
                await model.PutProfileAsync(null, "a", null, token).ConfigureAwait(false);
                await model.PutProfileAsync(null, "b", null, token).ConfigureAwait(false);
                List<string> errors = await model.PutProfileAsync("b", "A", null, token).ConfigureAwait(false);
                MuxAssert.IsTrue(errors.Count > 0, "duplicate refused");
                errors = await model.PutRuleAsync(null, RoutingTestSupport.Rule("x", new RoutingCondition { CallKind = "bogus" }), token).ConfigureAwait(false);
                MuxAssert.IsTrue(errors.Count > 0, "bad call kind refused");
                RoutingConfig stored = new RoutingStore(dir).Load();
                MuxAssert.AreEqual("b", stored.Profiles[1].Name, "rename not saved");
                MuxAssert.AreEqual(0, stored.Profiles[1].Rules.Count, "rule not saved");
                errors = await model.SetActiveAsync("missing", token).ConfigureAwait(false);
                MuxAssert.IsTrue(errors.Count > 0, "unknown active refused");
                MuxAssert.IsNull(new RoutingStore(dir).Load().ActiveProfile, "active unchanged");
            }));
            add("DesktopEditorReloadKeepsSelection", "The desktop editor keeps the selected profile across reloads and falls back to the active one", token => RoutingTestSupport.WithTempAsync(async dir =>
            {
                RoutingConfig config = new RoutingConfig { ActiveProfile = "b" };
                config.Profiles.Add(RoutingTestSupport.Profile("a", RoutingTestSupport.Rule("x")));
                config.Profiles.Add(RoutingTestSupport.Profile("b", RoutingTestSupport.Rule("y")));
                await new RoutingStore(dir).SaveAsync(config, token).ConfigureAwait(false);
                RoutingEditorModel model = new RoutingEditorModel(dir);
                model.Reload();
                MuxAssert.AreEqual("b", model.Selected, "active selected first");
                model.Select("a");
                model.Reload();
                MuxAssert.AreEqual("a", model.Selected, "selection kept");
                model.Select("nope");
                MuxAssert.AreEqual("b", model.Selected, "unknown falls back to active");
                MuxAssert.IsTrue(model.Warnings(new[] { "x" }).Count > 0, "unconfigured endpoint y warned");
            }));
            addSync("DesktopNoticesAndConditions", "Desktop notices show the route and unpriced models; conditions use the terminal form", () =>
            {
                string line = RoutingEditorModel.RouteNotice(new RouteSelectedEvent { Profile = "frugal", Rule = "rule 1", EndpointName = "haiku", Model = "claude-haiku", Warning = "w" });
                MuxAssert.Contains("frugal", line, "profile");
                MuxAssert.Contains("haiku", line, "endpoint");
                MuxAssert.Contains("w", line, "warning");
                MuxAssert.IsNull(RoutingEditorModel.SpendNotice(new SpendStatusEvent { RunUsd = 1 }), "no notice for totals");
                MuxAssert.Contains("mystery", RoutingEditorModel.SpendNotice(new SpendStatusEvent { UnpricedModel = "mystery" }) ?? String.Empty, "unpriced");
                MuxAssert.AreEqual("mode=plan, callKind=title, context>70%", RoutingEditorModel.Conditions(new RoutingCondition { Mode = "plan", CallKind = "title", ContextAbovePercent = 70 }), "conditions");
                MuxAssert.AreEqual(Mux.Cli.Rendering.RoutingEventText.Conditions(null), RoutingEditorModel.Conditions(null), "catch-all label matches the terminal");
            });
            addSync("ConfigWatcherRoutingSection", "routing.json changes are reported as the routing config_changed section", () =>
            {
                MuxAssert.AreEqual("routing", ConfigFileWatcher.SectionOf(RoutingStore.FileName), "section");
            });
            addSync("EditorSurfacesWired", "The desktop window, palette, nav, and /routing; the dashboard page and nav; and the VS Code status item are wired", () =>
            {
                MuxAssert.IsTrue(((IList<string>)DesktopSlashCommands.Aliases).Contains("routing"), "desktop alias");
                MuxAssert.Contains("case \"/routing\":", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/DesktopSlashCommandRouter.cs"), "desktop slash");
                string launcher = RepositoryRoot.ReadText("src/Mux.Desktop/Shell/WindowLauncher.cs");
                MuxAssert.Contains("main.palette.routing", launcher, "desktop palette");
                MuxAssert.Contains("OpenRoutingWindow", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/MainWindowLayoutBuilder.cs"), "desktop nav");
                MuxAssert.Contains("RouteSelectedEvent", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/TranscriptRenderer.cs"), "desktop notices");
                MuxAssert.Contains("'/routing'", RepositoryRoot.ReadText("dashboard/src/routes.ts"), "dashboard nav");
                MuxAssert.Contains("RoutingPage", RepositoryRoot.ReadText("dashboard/src/pages/config/routes.tsx"), "dashboard route");
                MuxAssert.Contains("getRoutingSettings", RepositoryRoot.ReadText("sdk/typescript/src/rest/generated/api/settings.ts"), "sdk regenerated");
                MuxAssert.Contains("spend_status", RepositoryRoot.ReadText("WEBSOCKETS_API.md"), "websocket docs");
                MuxAssert.Contains("putRoutingSettings", RepositoryRoot.ReadText("src/Mux.VSCode/src/routing/RoutingStatusBar.ts"), "vscode status");
            });
        }

        #endregion
    }
}
