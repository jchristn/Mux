namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Plugins;
    using Mux.Core.Settings;
    using Mux.Core.Subagents;
    using Mux.Core.Telemetry;
    using Mux.Desktop.Services;
    using Touchstone.Core;

    /// <summary>
    /// The per-record editing path every desktop window and terminal editor takes for the config types other than
    /// endpoints (ENDPOINT_SYNC_PLAN.md task P2.13): <see cref="ConfigRecordEditor{TDocument, TRecord}"/> over the
    /// mutations services, field-only patches, list edits applied as one change, keyed-entry edits, and
    /// <see cref="DesktopConfigEdit"/>. In every case a change made by another writer after the editor read the file
    /// is kept.
    /// </summary>
    public static class ConfigRecordEditorSuite
    {
        private const string SuiteId = "ConfigRecordEditor";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Config record editors", new List<TestCaseDescriptor>
            {
                InDir("EditWritesOnlyChangedFields", "A form edit writes only the fields it changed; a field changed elsewhere meanwhile keeps its value", (string dir) =>
                {
                    ConfigRecordEditor<SubagentsFile, SubagentDefinition> editor = Subagents(dir);
                    editor.Add(new SubagentDefinition { Name = "reviewer", Description = "d", EndpointName = "m1" });
                    SubagentDefinition shown = editor.Load().Single(x => x.Name == "reviewer");
                    SubagentDefinition before = editor.Snapshot(shown);

                    SubagentDefinition elsewhere = editor.Snapshot(shown);
                    elsewhere.EndpointName = "changed-elsewhere";
                    new SubagentMutations(dir, EndpointChangeOriginEnum.Rest).Replace(shown.Id!, elsewhere);

                    shown.Description = "edited in the form";
                    List<SubagentDefinition> saved = editor.Edit(before, shown);
                    SubagentDefinition stored = saved.Single(x => x.Name == "reviewer");
                    MuxAssert.AreEqual("edited in the form", stored.Description, "the form's change is saved");
                    MuxAssert.AreEqual("changed-elsewhere", stored.EndpointName, "the other writer's change is kept");
                    MuxAssert.AreEqual(before.Id, stored.Id, "the id is kept");

                    string revision = File.ReadAllText(Path.Combine(dir, SubagentStore.FileName));
                    editor.Edit(editor.Snapshot(stored), stored);
                    MuxAssert.AreEqual(revision, File.ReadAllText(Path.Combine(dir, SubagentStore.FileName)), "an edit that changes nothing writes nothing");
                }),

                InDir("AddAndDeleteKeepConcurrentRecords", "Adding and deleting from a window opened before another writer added a record keeps it", (string dir) =>
                {
                    ConfigRecordEditor<McpServersFile, McpServerConfig> editor = new ConfigRecordEditor<McpServersFile, McpServerConfig>(new McpServerMutations(dir, EndpointChangeOriginEnum.Local));
                    editor.Add(new McpServerConfig { Name = "alpha", Command = "a" });
                    List<McpServerConfig> window = editor.Load();

                    new McpServerMutations(dir, EndpointChangeOriginEnum.Rest).Add(new McpServerConfig { Name = "gamma", Command = "g" });
                    List<McpServerConfig> saved = editor.Add(new McpServerConfig { Name = "beta", Command = "b" });
                    MuxAssert.AreEqual(3, saved.Count, "all three are stored");

                    saved = editor.Delete(window.Single().Id);
                    MuxAssert.IsTrue(saved.Select(s => s.Name).OrderBy(n => n).SequenceEqual(new[] { "beta", "gamma" }), "only the deleted server is gone");
                    MuxAssert.AreEqual(2, editor.Delete(window.Single().Id).Count, "deleting one already gone is not an error");
                    MuxAssert.Throws<ConfigRecordConflictException>(() => editor.Add(new McpServerConfig { Name = "GAMMA" }), "a name added elsewhere is refused rather than overwritten");
                }),

                InDir("ApplyEditsIsOneMerge", "A list editor's adds, edits, and removals are applied in one change; records added elsewhere are kept", (string dir) =>
                {
                    PromptProfileMutations mutations = new PromptProfileMutations(dir, EndpointChangeOriginEnum.Local);
                    mutations.Add(new PromptProfile { Name = "a", IsActive = true, SystemPrompt = "sa" });
                    mutations.Add(new PromptProfile { Name = "b", SystemPrompt = "sb" });
                    List<PromptProfile> opened = mutations.Store.Load();
                    List<PromptProfile> edited = opened.Select(ConfigRecordFields.Copy).ToList();
                    PromptProfile openedA = opened.Single(p => p.Name == "a");

                    mutations.Add(new PromptProfile { Name = "elsewhere" });
                    PromptProfile aElsewhere = ConfigRecordFields.Copy(openedA);
                    aElsewhere.CompactionPrompt = "compaction-elsewhere";
                    mutations.Replace(openedA.Id!, aElsewhere);

                    PromptProfile editedA = edited.Single(p => p.Name == "a");
                    editedA.SystemPrompt = "sa-edited";
                    editedA.IsActive = false;
                    edited.RemoveAll(p => p.Name == "b");
                    edited.Add(new PromptProfile { Name = "c", IsActive = true });
                    ConfigChangeSet<List<PromptProfile>> changes = mutations.ApplyEdits(opened, edited);

                    List<PromptProfile> stored = mutations.Store.Load();
                    List<string> names = stored.Select(p => p.Name).ToList();
                    MuxAssert.IsTrue(names.Contains("a") && names.Contains("elsewhere") && names.Contains("c") && !names.Contains("b"), "b removed, c added, the other writer's profile kept: " + string.Join(",", names));
                    PromptProfile a = stored.Single(p => p.Name == "a");
                    MuxAssert.AreEqual("sa-edited", a.SystemPrompt, "the edited field");
                    MuxAssert.AreEqual("compaction-elsewhere", a.CompactionPrompt, "a field changed elsewhere is kept");
                    MuxAssert.AreEqual("c", stored.Single(p => p.IsActive).Name, "exactly one active: the new one");
                    MuxAssert.AreEqual(3, changes.Ids.Count, "the change set names a, b, and c");
                }),

                InDir("ExclusiveFlagsOnAddAndPatch", "Adding or editing a profile to active, or a provider to default, clears the flag on the others", (string dir) =>
                {
                    PromptProfileMutations prompts = new PromptProfileMutations(dir, EndpointChangeOriginEnum.Local);
                    prompts.Add(new PromptProfile { Name = "first", IsActive = true });
                    prompts.Add(new PromptProfile { Name = "second", IsActive = true });
                    MuxAssert.AreEqual("second", prompts.Store.Load().Single(p => p.IsActive).Name, "an added active profile becomes the active one");

                    SearchProviderMutations providers = new SearchProviderMutations(dir, EndpointChangeOriginEnum.Local);
                    ConfigRecordEditor<MuxSettings, ExternalSearchProviderConfig> editor = new ConfigRecordEditor<MuxSettings, ExternalSearchProviderConfig>(providers);
                    editor.Add(Provider("one", isDefault: true));
                    editor.Add(Provider("two", isDefault: false));
                    ExternalSearchProviderConfig two = editor.Load().Single(p => p.Name == "two");
                    ExternalSearchProviderConfig after = editor.Snapshot(two);
                    after.IsDefault = true;
                    List<ExternalSearchProviderConfig> saved = editor.Edit(two, after);
                    MuxAssert.AreEqual("two", saved.Single(p => p.IsDefault).Name, "the edited provider is the only default");
                }),

                InDir("OptionsChangeOneSwitch", "Changing one search switch leaves the other switch, the providers, and the rest of settings.json", (string dir) =>
                {
                    SearchProviderMutations providers = new SearchProviderMutations(dir, EndpointChangeOriginEnum.Local);
                    providers.Add(Provider("one", isDefault: true));
                    providers.SetOptions(true, true);
                    providers.UpdateOptions(null, false);
                    using (SettingsLoader.PushConfigDirectoryOverride(dir))
                    {
                        MuxSettings settings = SettingsLoader.LoadSettings();
                        MuxAssert.IsTrue(settings.ExternalSearch.Enabled, "the switch not passed is kept");
                        MuxAssert.IsFalse(settings.ExternalSearch.AllowFallback, "the switch passed is set");
                        MuxAssert.AreEqual(1, settings.ExternalSearch.Providers.Count, "the providers are kept");
                    }
                }),

                InDir("HooksAndCommandsEditSeparately", "Editing a hook keeps the custom commands in the same file, including one added elsewhere", (string dir) =>
                {
                    ConfigRecordEditor<PluginConfig, HookDefinition> hooks = new ConfigRecordEditor<PluginConfig, HookDefinition>(new HookMutations(dir, EndpointChangeOriginEnum.Local));
                    hooks.Add(new HookDefinition { Name = "h", Command = "one" });
                    HookDefinition shown = hooks.Load().Single();
                    HookDefinition before = hooks.Snapshot(shown);
                    new CustomCommandMutations(dir, EndpointChangeOriginEnum.Rest).Add(new CustomCommandDefinition { Name = "deploy", Command = "x" });
                    shown.Command = "two";
                    hooks.Edit(before, shown);
                    MuxAssert.AreEqual("two", new HookStore(dir).Load().Single().Command, "the hook is edited");
                    MuxAssert.AreEqual("deploy", new CustomCommandStore(dir).Load().Single().Name, "the command added elsewhere is kept");
                }),

                InDir("KeyedEditsKeepOtherKeys", "Keybinding and pricing edits change only the keys the action touched; a rename is one change", (string dir) =>
                {
                    KeybindingMutations keys = new KeybindingMutations(dir, EndpointChangeOriginEnum.Local);
                    keys.Set("app.quit", "ctrl+q");
                    Dictionary<string, string?> before = keys.Store.LoadEntries();
                    keys.Set("app.help", "f1");
                    Dictionary<string, string?> after = new Dictionary<string, string?>(before, StringComparer.Ordinal) { ["app.quit"] = "ctrl+w" };
                    keys.ApplyEdits(before, after);
                    Dictionary<string, string?> stored = keys.Store.LoadEntries();
                    MuxAssert.AreEqual("ctrl+w", stored["app.quit"], "the edited key");
                    MuxAssert.AreEqual("f1", stored["app.help"], "the key set elsewhere is kept");
                    keys.ApplyEdits(stored, new Dictionary<string, string?> { ["app.help"] = "f1" });
                    MuxAssert.IsFalse(keys.Store.LoadEntries().ContainsKey("app.quit"), "a key the editor removed is removed");

                    PricingMutations pricing = new PricingMutations(dir, EndpointChangeOriginEnum.Local);
                    pricing.ReplaceTable(new PricingTable { Version = "v", Models = new Dictionary<string, ModelPricing> { ["old-name"] = new ModelPricing { InputPerMTok = 1 } } });
                    Dictionary<string, ModelPricing> shown = pricing.Store.LoadEntries();
                    pricing.Set("added-elsewhere", new ModelPricing { InputPerMTok = 5 });
                    ConfigChangeSet<Dictionary<string, ModelPricing>> renamed = pricing.ApplyEdits(shown, new Dictionary<string, ModelPricing> { ["new-name"] = new ModelPricing { InputPerMTok = 1 } });
                    Dictionary<string, ModelPricing> models = pricing.Store.LoadEntries();
                    MuxAssert.IsTrue(models.ContainsKey("new-name") && !models.ContainsKey("old-name"), "renamed in one change");
                    MuxAssert.IsTrue(models.ContainsKey("added-elsewhere"), "the model added elsewhere is kept");
                    MuxAssert.AreEqual(2, renamed.Ids.Count, "the change names the old and new keys");
                }),

                new TestCaseDescriptor(SuiteId, "DesktopEditFallsBackToStored", "A failed desktop save shows what is stored; a failed reload keeps what is shown", (CancellationToken ct) =>
                {
                    List<string> stored = new List<string> { "stored" };
                    MuxAssert.AreEqual("saved", DesktopConfigEdit.Apply(() => new List<string> { "saved" }, () => stored)!.Single(), "the saved state");
                    MuxAssert.AreEqual("stored", DesktopConfigEdit.Apply<List<string>>(() => throw new ConfigRecordConflictException("x", "taken"), () => stored)!.Single(), "the stored state after a failure");
                    MuxAssert.IsNull(DesktopConfigEdit.Apply<List<string>>(() => throw new IOException("busy"), () => throw new IOException("unreadable")), "null keeps the shown state");
                    List<string> shown = new List<string> { "shown" };
                    DesktopConfigEdit.Show(shown, null);
                    MuxAssert.AreEqual("shown", shown.Single(), "null leaves the list");
                    DesktopConfigEdit.Show(shown, stored);
                    MuxAssert.AreEqual("stored", shown.Single(), "a state replaces the list");
                    return Task.CompletedTask;
                })
            });
        }

        private static ConfigRecordEditor<SubagentsFile, SubagentDefinition> Subagents(string dir)
        {
            return new ConfigRecordEditor<SubagentsFile, SubagentDefinition>(new SubagentMutations(dir, EndpointChangeOriginEnum.Local));
        }

        private static ExternalSearchProviderConfig Provider(string name, bool isDefault)
        {
            return new ExternalSearchProviderConfig { Name = name, ProviderType = "tavily", Endpoint = "http://127.0.0.1:9/search", ApiKey = "k", Enabled = true, IsDefault = isDefault };
        }

        private static TestCaseDescriptor InDir(string caseId, string displayName, Action<string> body)
        {
            return new TestCaseDescriptor(SuiteId, caseId, displayName, (CancellationToken ct) =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux_cfgeditor_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    body(dir);
                }
                finally
                {
                    try
                    {
                        Directory.Delete(dir, true);
                    }
                    catch (IOException)
                    {
                    }
                }

                return Task.CompletedTask;
            });
        }
    }
}
