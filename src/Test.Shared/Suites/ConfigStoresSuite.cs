namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Plugins;
    using Mux.Core.Settings;
    using Mux.Core.Subagents;
    using Mux.Core.Telemetry;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// The per-record configuration stores and mutations services (ENDPOINT_SYNC_PLAN.md task P2.12, last paragraph,
    /// and section 12.2): ids on every config type (MCP servers, prompt profiles, subagents, hooks, custom commands,
    /// search providers), per-record create, replace, and delete, keyed entries for keybindings and pricing, the
    /// cross-process lock, and the refusal to overwrite a file that does not parse. No configuration export route
    /// exists yet, so export masking is not covered here.
    /// </summary>
    public static class ConfigStoresSuite
    {
        private const string SuiteId = "ConfigStores";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Config stores and mutations", new List<TestCaseDescriptor>
            {
                InDir("IdsOnEveryConfigType", "Loading files without ids gives every record an id with its type's prefix, saved so later loads agree", (string dir) =>
                {
                    File.WriteAllText(Path.Combine(dir, McpServerStore.FileName), "{\"servers\":[{\"name\":\"a\",\"command\":\"x\"},{\"name\":\"b\",\"command\":\"y\"}]}");
                    File.WriteAllText(Path.Combine(dir, PromptStore.FileName), "{\"prompts\":[{\"name\":\"a\",\"isActive\":true},{\"name\":\"b\"}],\"operational\":{\"k\":\"v\"}}");
                    File.WriteAllText(Path.Combine(dir, SubagentStore.FileName), "{\"subagents\":[{\"name\":\"a\"},{\"name\":\"b\"}]}");
                    File.WriteAllText(Path.Combine(dir, HookStore.FileName), "{\"hooks\":[{\"command\":\"h1\"},{\"command\":\"h2\"}],\"commands\":[{\"name\":\"c1\",\"command\":\"x\"},{\"name\":\"c2\",\"command\":\"y\"}]}");
                    File.WriteAllText(Path.Combine(dir, SettingsStore.FileName), "{\"externalSearch\":{\"enabled\":true,\"providers\":[{\"name\":\"a\",\"providerType\":\"tavily\"},{\"name\":\"b\",\"providerType\":\"you\"}]}}");

                    CheckIds("mcp_", () => new McpServerStore(dir).Load());
                    CheckIds("prm_", () => new PromptStore(dir).Load());
                    CheckIds("sag_", () => new SubagentStore(dir).Load());
                    CheckIds("hok_", () => new HookStore(dir).Load());
                    CheckIds("cmd_", () => new CustomCommandStore(dir).Load());
                    CheckIds("srp_", () => new SearchProviderStore(dir).Load());

                    string mcp = File.ReadAllText(Path.Combine(dir, McpServerStore.FileName));
                    MuxAssert.IsFalse(mcp.Contains("mcpPath", StringComparison.Ordinal), "only the ids are added to a file (a default left out stays out)");
                    MuxAssert.Contains("\"k\"", File.ReadAllText(Path.Combine(dir, PromptStore.FileName)), "the operational overrides beside the profiles are kept");

                    List<string?> providerIds = new SearchProviderStore(dir).Load().Select(p => p.Id).ToList();
                    using (SettingsLoader.PushConfigDirectoryOverride(dir))
                    {
                        MuxAssert.IsTrue(providerIds.SequenceEqual(SettingsLoader.LoadSettings().ExternalSearch.Providers.Select(p => p.Id)), "loading the settings (which normalizes them) keeps the provider ids");
                    }
                }),

                InDir("ReMintsDuplicatedId", "Of two records with the same id, the first keeps it and the later gets a new one", (string dir) =>
                {
                    File.WriteAllText(Path.Combine(dir, McpServerStore.FileName), "{\"servers\":[{\"id\":\"mcp_same\",\"name\":\"a\"},{\"id\":\"mcp_same\",\"name\":\"b\"}]}");
                    List<McpServerConfig> loaded = new McpServerStore(dir).Load();
                    MuxAssert.AreEqual("mcp_same", loaded[0].Id, "the first keeps its id");
                    MuxAssert.IsTrue(loaded[1].Id != "mcp_same" && loaded[1].Id!.StartsWith("mcp_", StringComparison.Ordinal), "the later is re-minted");
                }),

                InDir("WholeListSaveKeepsIds", "A whole-list save of records without ids keeps the id each name has on disk", (string dir) =>
                {
                    PromptStore prompts = new PromptStore(dir);
                    prompts.Save(new List<PromptProfile> { new PromptProfile { Name = "a", IsActive = true }, new PromptProfile { Name = "b" } });
                    Dictionary<string, string?> before = prompts.Load().ToDictionary(p => p.Name, p => p.Id);
                    prompts.Save(new List<PromptProfile> { new PromptProfile { Name = "b", SystemPrompt = "changed" }, new PromptProfile { Name = "a", IsActive = true } });
                    foreach (PromptProfile profile in prompts.Load()) MuxAssert.AreEqual(before[profile.Name], profile.Id, "profile " + profile.Name + " keeps its id");

                    new SearchProviderMutations(dir, EndpointChangeOriginEnum.Local).Add(Provider("p1"));
                    string? providerId = new SearchProviderStore(dir).Load().Single().Id;
                    using (SettingsLoader.PushConfigDirectoryOverride(dir))
                    {
                        MuxSettings settings = SettingsLoader.LoadSettings();
                        settings.ExternalSearch.Providers[0].Id = null;
                        settings.ToolTimeoutMs = 54321;
                        SettingsLoader.SaveSettings(settings);
                    }

                    MuxAssert.AreEqual(providerId, new SearchProviderStore(dir).Load().Single().Id, "a whole-settings save of a copy without ids keeps the provider id");
                }),

                InDir("CrudMcpServers", "MCP servers: add, replace, and delete by id; names are unique", (string dir) =>
                {
                    McpServerMutations m = new McpServerMutations(dir, EndpointChangeOriginEnum.Local);
                    Crud(m, "mcp_", n => new McpServerConfig { Name = n, Command = "run" }, s => s.Command = "edited", s => s.Command);
                    m.Add(new McpServerConfig { Name = "taken" });
                    MuxAssert.Throws<ConfigRecordConflictException>(() => m.Add(new McpServerConfig { Name = "TAKEN" }), "a name in use (any case) is refused");
                    MuxAssert.Throws<ArgumentException>(() => m.Add(new McpServerConfig { Name = " " }), "a blank name is refused");
                }),

                InDir("CrudPromptProfiles", "Prompt profiles: add, replace, delete, and set active by id; exactly one stays active", (string dir) =>
                {
                    PromptProfileMutations m = new PromptProfileMutations(dir, EndpointChangeOriginEnum.Local);
                    Crud(m, "prm_", n => new PromptProfile { Name = n, SystemPrompt = "s" }, p => p.SystemPrompt = "edited", p => p.SystemPrompt);
                    string id = m.Add(new PromptProfile { Name = "focus" }).Ids.Single();
                    m.SetActive(id);
                    List<PromptProfile> loaded = m.Store.Load();
                    MuxAssert.AreEqual(1, loaded.Count(p => p.IsActive), "one profile is active");
                    MuxAssert.AreEqual(id, loaded.Single(p => p.IsActive).Id, "the chosen one");
                }),

                InDir("CrudSubagents", "Subagents: add, replace, and delete by id", (string dir) =>
                {
                    SubagentMutations m = new SubagentMutations(dir, EndpointChangeOriginEnum.Local);
                    Crud(m, "sag_", n => new SubagentDefinition { Name = n, Description = "d", AllowedTools = new List<string> { "read_file" } }, s => s.Description = "edited", s => s.Description);
                }),

                InDir("CrudHooksAndCommands", "Hooks and custom commands share hooks.json: each keeps the other's records; hook names may repeat", (string dir) =>
                {
                    HookMutations hooks = new HookMutations(dir, EndpointChangeOriginEnum.Local);
                    CustomCommandMutations commands = new CustomCommandMutations(dir, EndpointChangeOriginEnum.Local);
                    Crud(hooks, "hok_", n => new HookDefinition { Name = n, Command = "echo" }, h => h.Command = "edited", h => h.Command);
                    Crud(commands, "cmd_", n => new CustomCommandDefinition { Name = n, Command = "echo" }, c => c.Command = "edited", c => c.Command);
                    hooks.Add(new HookDefinition { Command = "one" });
                    hooks.Add(new HookDefinition { Command = "two" });
                    commands.Add(new CustomCommandDefinition { Name = "deploy", Command = "x" });
                    MuxAssert.AreEqual(2, new HookStore(dir).Load().Count(h => h.Name.Length == 0), "two unnamed hooks");
                    MuxAssert.AreEqual(1, new CustomCommandStore(dir).Load().Count(c => c.Name == "deploy"), "the command survives the hook writes");
                    MuxAssert.Throws<ConfigRecordConflictException>(() => commands.Add(new CustomCommandDefinition { Name = "Deploy" }), "command names are unique");
                }),

                InDir("CrudSearchProviders", "Search providers: add, replace, delete, set default, and set options, keeping the rest of settings.json", (string dir) =>
                {
                    using (SettingsLoader.PushConfigDirectoryOverride(dir))
                    {
                        MuxSettings settings = SettingsLoader.LoadSettings();
                        settings.ToolTimeoutMs = 12345;
                        SettingsLoader.SaveSettings(settings);
                    }

                    SearchProviderMutations m = new SearchProviderMutations(dir, EndpointChangeOriginEnum.Local);
                    Crud(m, "srp_", n => Provider(n), p => p.ProviderType = "edited", p => p.ProviderType);
                    string first = m.Add(Provider("first")).Ids.Single();
                    string second = m.Add(Provider("second")).Ids.Single();
                    m.SetDefault(second);
                    MuxAssert.AreEqual(second, m.Store.Load().Single(p => p.IsDefault).Id, "the chosen provider is the default");
                    ConfigChangeSet<List<ExternalSearchProviderConfig>> options = m.SetOptions(true, false);
                    MuxAssert.IsTrue(options.Changed && options.Ids.Count == 0, "options change the file but no provider");
                    using (SettingsLoader.PushConfigDirectoryOverride(dir))
                    {
                        MuxSettings reloaded = SettingsLoader.LoadSettings();
                        MuxAssert.IsTrue(reloaded.ExternalSearch.Enabled && !reloaded.ExternalSearch.AllowFallback, "the options are saved");
                        MuxAssert.AreEqual(12345, reloaded.ToolTimeoutMs, "the rest of settings.json is kept");
                        MuxAssert.AreEqual(first, reloaded.ExternalSearch.Providers.First().Id, "the providers keep their ids");
                    }
                }),

                InDir("KeyedKeybindings", "Keybindings are keyed by command id: set, unbind, remove, and replace all", (string dir) =>
                {
                    KeybindingMutations m = new KeybindingMutations(dir, EndpointChangeOriginEnum.Local);
                    m.ReplaceAll(new Dictionary<string, string?>());
                    ConfigChangeSet<Dictionary<string, string?>> set = m.Set("app.quit", "ctrl+q");
                    MuxAssert.AreEqual("app.quit", set.Ids.Single(), "the change names the key");
                    m.Set("app.help", null);
                    Dictionary<string, string?> loaded = new KeybindingStore(dir).Load();
                    MuxAssert.AreEqual("ctrl+q", loaded["app.quit"], "a chord is bound");
                    MuxAssert.IsTrue(loaded.ContainsKey("app.help") && loaded["app.help"] == null, "a null chord unbinds the default");
                    MuxAssert.IsFalse(m.Set("app.quit", "ctrl+q").Changed, "setting the same chord changes nothing");
                    m.Remove("app.help");
                    MuxAssert.IsFalse(new KeybindingStore(dir).Load().ContainsKey("app.help"), "remove resets to the default");
                    MuxAssert.Throws<ConfigRecordNotFoundException>(() => m.Remove("app.help"), "removing a missing key is refused");
                }),

                InDir("KeyedPricing", "Pricing is keyed by model (any case): set and remove keep the other models and the version", (string dir) =>
                {
                    PricingMutations m = new PricingMutations(dir, EndpointChangeOriginEnum.Local);
                    m.ReplaceTable(new PricingTable { Version = "v-test", Models = new Dictionary<string, ModelPricing> { ["model-a"] = new ModelPricing { InputPerMTok = 1 } } });
                    m.Set("Model-B", new ModelPricing { InputPerMTok = 2, OutputPerMTok = 3 });
                    PricingTable table = new PricingStore(dir).Load();
                    MuxAssert.AreEqual("v-test", table.Version, "the version is kept");
                    MuxAssert.AreEqual(2, table.Models.Count, "both models");
                    MuxAssert.IsTrue(table.TryGetPricing("model-b", out ModelPricing? b) && b!.OutputPerMTok == 3, "lookup ignores case");
                    m.Remove("MODEL-A");
                    MuxAssert.AreEqual("Model-B", new PricingStore(dir).Load().Models.Keys.Single(), "only the removed model is gone");
                }),

                InDir("ParseErrorNeverOverwritesFile", "A file that does not parse is never overwritten; runtime readers that always tolerated it still load", (string dir) =>
                {
                    const string Broken = "{ \"broken\": ";
                    foreach (string name in new[] { McpServerStore.FileName, PromptStore.FileName, SubagentStore.FileName, HookStore.FileName, KeybindingStore.FileName, PricingStore.FileName, SettingsStore.FileName })
                    {
                        File.WriteAllText(Path.Combine(dir, name), Broken);
                    }

                    MuxAssert.Throws<ConfigFileJsonException>(() => new McpServerMutations(dir, EndpointChangeOriginEnum.Local).Add(new McpServerConfig { Name = "x" }), "MCP servers");
                    MuxAssert.Throws<ConfigFileJsonException>(() => new PromptProfileMutations(dir, EndpointChangeOriginEnum.Local).Add(new PromptProfile { Name = "x" }), "prompts");
                    MuxAssert.Throws<ConfigFileJsonException>(() => new PromptStore(dir).SetOperational("k", "v"), "operational prompts");
                    MuxAssert.Throws<ConfigFileJsonException>(() => new SubagentStore(dir).Save(new List<SubagentDefinition>()), "subagents (a whole-list save from an empty load)");
                    MuxAssert.Throws<ConfigFileJsonException>(() => new HookMutations(dir, EndpointChangeOriginEnum.Local).Add(new HookDefinition { Command = "x" }), "hooks");
                    MuxAssert.Throws<ConfigFileJsonException>(() => new KeybindingStore(dir).Save(new Dictionary<string, string?>()), "keybindings");
                    MuxAssert.Throws<ConfigFileJsonException>(() => new PricingMutations(dir, EndpointChangeOriginEnum.Local).Set("m", new ModelPricing()), "pricing");
                    MuxAssert.Throws<ConfigFileJsonException>(() => new SearchProviderMutations(dir, EndpointChangeOriginEnum.Local).Add(Provider("x")), "search providers");
                    foreach (string name in new[] { McpServerStore.FileName, PromptStore.FileName, SubagentStore.FileName, HookStore.FileName, KeybindingStore.FileName, PricingStore.FileName, SettingsStore.FileName })
                    {
                        MuxAssert.AreEqual(Broken, File.ReadAllText(Path.Combine(dir, name)), name + " is untouched");
                    }

                    MuxAssert.Throws<ConfigFileJsonException>(() => new McpServerStore(dir).Load(), "loading MCP servers reports the error");
                    MuxAssert.AreEqual(0, new SubagentStore(dir).Load().Count, "subagents load as empty");
                    MuxAssert.AreEqual(0, new PromptStore(dir).Load().Count, "prompts load as empty");
                    MuxAssert.AreEqual(0, new KeybindingStore(dir).Load().Count, "keybindings load as empty");
                    MuxAssert.IsTrue(new PricingStore(dir).Load().Models.Count > 0, "pricing loads the defaults");
                }),

                InDir("ConcurrentAddsAllKept", "Adds from many threads, each with its own store, interleave under the lock and lose nothing", (string dir) =>
                {
                    List<Task> tasks = new List<Task>();
                    for (int t = 0; t < 6; t++)
                    {
                        int thread = t;
                        tasks.Add(Task.Run(() =>
                        {
                            for (int i = 0; i < 8; i++)
                            {
                                new McpServerMutations(dir, EndpointChangeOriginEnum.Local).Add(new McpServerConfig { Name = "s-" + thread + "-" + i });
                                new HookMutations(dir, EndpointChangeOriginEnum.Local).Add(new HookDefinition { Command = "h-" + thread + "-" + i });
                                new CustomCommandMutations(dir, EndpointChangeOriginEnum.Local).Add(new CustomCommandDefinition { Name = "c-" + thread + "-" + i });
                            }
                        }));
                    }

                    Task.WaitAll(tasks.ToArray());
                    MuxAssert.AreEqual(48, new McpServerStore(dir).Load().Count, "every MCP server");
                    MuxAssert.AreEqual(48, new HookStore(dir).Load().Count(h => h.Command.StartsWith("h-", StringComparison.Ordinal)), "every hook");
                    MuxAssert.AreEqual(48, new CustomCommandStore(dir).Load().Count(c => c.Name.StartsWith("c-", StringComparison.Ordinal)), "every command");
                    MuxAssert.AreEqual(48, new McpServerStore(dir).Load().Select(s => s.Id).Distinct().Count(), "distinct ids");
                }),

                InDir("ChangeSetNamesChangedRecords", "A change set names exactly the records that changed and reports a no-op as unchanged", (string dir) =>
                {
                    McpServerMutations m = new McpServerMutations(dir, EndpointChangeOriginEnum.Rest);
                    string a = m.Add(new McpServerConfig { Name = "a", Command = "x" }).Ids.Single();
                    m.Add(new McpServerConfig { Name = "b", Command = "y" });
                    ConfigChangeSet<List<McpServerConfig>> replaced = m.Replace(a, new McpServerConfig { Name = "a", Command = "z" });
                    MuxAssert.AreEqual(a, replaced.Ids.Single(), "only the replaced record");
                    MuxAssert.AreEqual(EndpointChangeOriginEnum.Rest, replaced.Origin, "the origin");
                    MuxAssert.AreEqual(ConfigChangeKindEnum.Replace, replaced.Kind, "the kind");
                    MuxAssert.IsTrue(replaced.Changed, "the file changed");
                    ConfigChangeSet<List<McpServerConfig>> same = m.Replace(a, new McpServerConfig { Name = "a", Command = "z" });
                    MuxAssert.IsFalse(same.Changed, "the same value changes nothing");
                    MuxAssert.AreEqual(0, same.Ids.Count, "no ids");
                }),

                InDir("OperationalOverrideKeepsProfiles", "Setting one operational override keeps the profiles, their ids, and the other overrides", (string dir) =>
                {
                    PromptStore store = new PromptStore(dir);
                    store.Save(new List<PromptProfile> { new PromptProfile { Name = "p", IsActive = true } });
                    string? id = store.Load().Single().Id;
                    MuxAssert.IsTrue(store.SetOperational("one", "1"), "the first key is set");
                    MuxAssert.IsTrue(store.SetOperational("two", "2"), "the second key is set");
                    MuxAssert.IsFalse(store.SetOperational("two", "2"), "the same value changes nothing");
                    MuxAssert.IsTrue(store.SetOperational("one", null), "clearing a key");
                    MuxAssert.AreEqual("2", store.LoadOperational().Single().Value, "only the other key is left");
                    MuxAssert.AreEqual(id, store.Load().Single().Id, "the profile keeps its id");
                }),

                new TestCaseDescriptor(SuiteId, "RestRecordRoutesKeepIdsAndSecrets", "The MCP record routes keep ids and a blank secret keeps the stored one; DELETE by name removes one server", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    McpServerMutations m = new McpServerMutations(hub.ConfigDirectory, EndpointChangeOriginEnum.Local);
                    McpServerConfig secret = new McpServerConfig { Name = "remote", Transport = McpTransportTypeEnum.Http, Url = "http://127.0.0.1:9/mcp" };
                    secret.Auth = new McpAuthConfig { Type = McpAuthTypeEnum.Bearer, BearerToken = "tok-1" };
                    string id = m.Add(secret).Ids.Single();
                    m.Add(new McpServerConfig { Name = "local", Command = "run" });

                    string body = "{\"name\":\"remote\",\"transport\":\"http\",\"url\":\"http://127.0.0.1:9/changed\",\"authType\":\"bearer\",\"authSecret\":\"\"}";
                    string reply = await hub.SendAsync(HttpMethod.Put, "/mcp-servers/" + id, body, ct).ConfigureAwait(false);
                    MuxAssert.DoesNotContain("tok-1", reply, "the secret is never returned");
                    McpServerConfig remote = m.Store.Load().Single(s => s.Name == "remote");
                    MuxAssert.AreEqual(id, remote.Id, "the server keeps its id");
                    MuxAssert.AreEqual("tok-1", remote.Auth.BearerToken, "the blank secret keeps the stored one");
                    MuxAssert.AreEqual("http://127.0.0.1:9/changed", remote.Url, "the edit is applied");

                    await hub.SendAsync(HttpMethod.Delete, "/mcp-servers/local", null, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("remote", m.Store.Load().Single().Name, "only the named server is deleted");
                }),

                new TestCaseDescriptor(SuiteId, "RestRecordRoutesIfMatch", "A stale If-Match on a record write answers 412 and changes nothing; the current revision is accepted", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    PromptProfileMutations m = new PromptProfileMutations(hub.ConfigDirectory, EndpointChangeOriginEnum.Local);
                    string id = m.Add(new PromptProfile { Name = "p", SystemPrompt = "one" }).Ids.Single();
                    string read = await hub.SendAsync(HttpMethod.Get, "/prompts/" + id, null, ct).ConfigureAwait(false);
                    string revision = System.Text.Json.JsonDocument.Parse(read).RootElement.GetProperty("revision").GetString()!;
                    m.Replace(id, new PromptProfile { Name = "p", SystemPrompt = "changed elsewhere" });

                    using HttpRequestMessage stale = new HttpRequestMessage(HttpMethod.Put, hub.ApiRoot + "/prompts/" + id) { Content = new StringContent("{\"name\":\"p\",\"systemPrompt\":\"mine\"}", System.Text.Encoding.UTF8, "application/json") };
                    stale.Headers.TryAddWithoutValidation("If-Match", "\"" + revision + "\"");
                    using HttpResponseMessage refused = await hub.SendRawAsync(stale, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(412, (int)refused.StatusCode, "stale revision refused");
                    MuxAssert.Contains("\"code\":\"PreconditionFailed\"", await refused.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "error code");
                    MuxAssert.AreEqual("changed elsewhere", m.Store.Load().Single(p => p.Id == id).SystemPrompt, "nothing changed");

                    string current = PromptProfileMutations.Revision(m.Store.Load().Single(p => p.Id == id));
                    using HttpRequestMessage fresh = new HttpRequestMessage(HttpMethod.Put, hub.ApiRoot + "/prompts/" + id) { Content = new StringContent("{\"name\":\"p\",\"systemPrompt\":\"mine\"}", System.Text.Encoding.UTF8, "application/json") };
                    fresh.Headers.TryAddWithoutValidation("If-Match", current);
                    using HttpResponseMessage accepted = await hub.SendRawAsync(fresh, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)accepted.StatusCode, "current revision accepted");
                    MuxAssert.AreEqual("mine", m.Store.Load().Single(p => p.Id == id).SystemPrompt, "the write applied");
                }),

                new TestCaseDescriptor(SuiteId, "RestMapRoutes", "Keybindings and pricing change one key at a time: PUT sets, DELETE resets, others are untouched", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    new KeybindingMutations(hub.ConfigDirectory, EndpointChangeOriginEnum.Local).Set("other.command", "ctrl+o");
                    await hub.SendAsync(HttpMethod.Put, "/keybindings/mux.save", "{\"chord\":\"ctrl+shift+s\"}", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("ctrl+shift+s", SettingsLoader.LoadKeybindings()["mux.save"], "set");
                    MuxAssert.AreEqual("ctrl+o", SettingsLoader.LoadKeybindings()["other.command"], "the other override is kept");
                    await hub.SendAsync(HttpMethod.Delete, "/keybindings/mux.save", null, ct).ConfigureAwait(false);
                    MuxAssert.IsFalse(SettingsLoader.LoadKeybindings().ContainsKey("mux.save"), "reset");

                    await hub.SendAsync(HttpMethod.Put, "/pricing/models/zzz-model-a", "{\"inputPerMTok\":1.5,\"cachedInputPerMTok\":0.5,\"outputPerMTok\":6}", ct).ConfigureAwait(false);
                    await hub.SendAsync(HttpMethod.Put, "/pricing/models/zzz-model-b", "{\"inputPerMTok\":2,\"outputPerMTok\":8}", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(1.5, SettingsLoader.LoadPricing().Models["zzz-model-a"].InputPerMTok, "price set");
                    string page = await hub.SendAsync(HttpMethod.Get, "/pricing/models?sortBy=modelId&sortDir=desc&pageSize=1", null, ct).ConfigureAwait(false);
                    MuxAssert.Contains("\"modelId\":\"zzz-model-b\"", page, "sorted and paged");
                    await hub.SendAsync(HttpMethod.Delete, "/pricing/models/zzz-model-a", null, ct).ConfigureAwait(false);
                    MuxAssert.IsFalse(SettingsLoader.LoadPricing().Models.ContainsKey("zzz-model-a"), "price removed");
                    MuxAssert.IsTrue(SettingsLoader.LoadPricing().Models.ContainsKey("zzz-model-b"), "the other price is kept");
                })
            });
        }

        private static ExternalSearchProviderConfig Provider(string name)
        {
            return new ExternalSearchProviderConfig { Name = name, ProviderType = "tavily", Endpoint = "http://127.0.0.1:9/search", ApiKey = "k" };
        }

        private static void CheckIds<TRecord>(string prefix, Func<List<TRecord>> load) where TRecord : class, IConfigRecord
        {
            List<TRecord> first = load();
            MuxAssert.AreEqual(2, first.Count, prefix + " records loaded");
            MuxAssert.IsTrue(first.All(r => r.Id != null && r.Id.StartsWith(prefix, StringComparison.Ordinal)), "every record has a " + prefix + " id");
            MuxAssert.AreEqual(2, first.Select(r => r.Id).Distinct().Count(), prefix + " ids differ");
            MuxAssert.IsTrue(first.Select(r => r.Id).SequenceEqual(load().Select(r => r.Id)), prefix + " ids were saved, so the next load sees the same ones");
        }

        private static void Crud<TDocument, TRecord>(ConfigRecordMutations<TDocument, TRecord> m, string prefix, Func<string, TRecord> make, Action<TRecord> edit, Func<TRecord, string> probe)
            where TDocument : class, new()
            where TRecord : class, IConfigRecord
        {
            ConfigChangeSet<List<TRecord>> added = m.Add(make("crud-one"));
            MuxAssert.AreEqual(ConfigChangeKindEnum.Add, added.Kind, "kind");
            string id = added.Ids.Single();
            MuxAssert.IsTrue(id.StartsWith(prefix, StringComparison.Ordinal), "a " + prefix + " id");
            int count = m.Store.Load().Count;

            TRecord stored = m.Find(id)!;
            MuxAssert.IsNotNull(stored, "the record is stored");
            string revision = ConfigRecordMutations<TDocument, TRecord>.Revision(stored);
            edit(stored);
            m.Replace(id, stored, revision);
            MuxAssert.AreEqual("edited", probe(m.Find(id)!), "the replacement is stored under the same id");
            MuxAssert.AreEqual(count, m.Store.Load().Count, "replace adds nothing");
            MuxAssert.Throws<ConfigRecordPreconditionFailedException>(() => m.Replace(id, stored, revision), "a stale revision is refused");
            MuxAssert.Throws<ConfigRecordNotFoundException>(() => m.Replace(prefix + "missing", stored), "an unknown id is refused");

            m.Delete(id);
            MuxAssert.IsNull(m.Find(id), "the record is deleted");
            MuxAssert.AreEqual(count - 1, m.Store.Load().Count, "only that record");
            MuxAssert.Throws<ConfigRecordNotFoundException>(() => m.Delete(id), "deleting it again is refused");
        }

        private static TestCaseDescriptor InDir(string caseId, string displayName, Action<string> body)
        {
            return new TestCaseDescriptor(SuiteId, caseId, displayName, (CancellationToken ct) =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux_cfgstores_" + Guid.NewGuid().ToString("N"));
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
