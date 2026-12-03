namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Utility;
    using Mux.Server;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// One case per endpoint data-loss bug found in 2.1.0 (ENDPOINT_SYNC_PLAN.md task P2.11,
    /// <c>mux-endpoint-analysis.md</c> section 0). Each case reproduces the bug on the unfixed code and passes once it is
    /// fixed, so none of them can come back unnoticed. Cases that involve the dashboard or VS Code drive a real hub
    /// over HTTP with the request those clients build, running the client's own JavaScript or TypeScript under node
    /// when node is installed.
    /// </summary>
    public static class EndpointDataLossRegressionSuite
    {
        private const string SuiteId = "EndpointDataLossRegression";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Endpoint data-loss regressions", new List<TestCaseDescriptor>
            {
                InConfig("SavePreservesAuthPlacement", "Saving endpoints keeps a header or query auth placement", (string dir, CancellationToken ct) =>
                {
                    SettingsLoader.SaveEndpoints(new List<EndpointConfig>
                    {
                        new EndpointConfig { Name = "query", AdapterType = AdapterTypeEnum.OpenAiCompatible, Model = "m", AuthPlacement = AuthPlacementEnum.Query, AuthParameterName = "key" },
                        new EndpointConfig { Name = "header", AdapterType = AdapterTypeEnum.Ollama, Model = "m", AuthPlacement = AuthPlacementEnum.Header, AuthParameterName = "x-api-key" }
                    });

                    List<EndpointConfig> loaded = SettingsLoader.LoadEndpoints();
                    MuxAssert.AreEqual(AuthPlacementEnum.Query, loaded.Single(e => e.Name == "query").AuthPlacement, "query placement survives a save");
                    MuxAssert.AreEqual(AuthPlacementEnum.Header, loaded.Single(e => e.Name == "header").AuthPlacement, "header placement survives a save");
                    return Task.CompletedTask;
                }),

                InConfig("SavePreservesAuthParameterName", "Saving endpoints keeps the auth parameter name", (string dir, CancellationToken ct) =>
                {
                    SettingsLoader.SaveEndpoints(new List<EndpointConfig>
                    {
                        new EndpointConfig { Name = "query", AdapterType = AdapterTypeEnum.OpenAiCompatible, Model = "m", AuthPlacement = AuthPlacementEnum.Query, AuthParameterName = "key" }
                    });

                    MuxAssert.AreEqual("key", SettingsLoader.LoadEndpoints().Single().AuthParameterName, "parameter name survives a save");
                    return Task.CompletedTask;
                }),

                InConfig("CloneCopiesEveryProperty", "Clone and the save path copy every EndpointConfig property, found by reflection", (string dir, CancellationToken ct) =>
                {
                    EndpointConfig filled = EndpointPropertyFiller.Filled();
                    filled.IsDefault = true;

                    List<string> cloneMissed = EndpointPropertyFiller.Differences(filled, filled.Clone(), includeNotPersisted: true);
                    MuxAssert.AreEqual(0, cloneMissed.Count, "Clone() copies every property: " + string.Join("; ", cloneMissed));

                    SettingsLoader.SaveEndpoints(new List<EndpointConfig> { filled });
                    List<string> saveMissed = EndpointPropertyFiller.Differences(filled, SettingsLoader.LoadEndpoints().Single(), includeNotPersisted: false);
                    MuxAssert.AreEqual(0, saveMissed.Count, "a save round trip keeps every persisted property: " + string.Join("; ", saveMissed));
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "WholeListSaveKeepsConcurrentAdds", "A whole-list PUT built from a stale read keeps an endpoint added elsewhere meanwhile", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    SettingsLoader.SaveEndpoints(new List<EndpointConfig>
                    {
                        new EndpointConfig { Name = "alpha", AdapterType = AdapterTypeEnum.Ollama, Model = "a", IsDefault = true },
                        new EndpointConfig { Name = "beta", AdapterType = AdapterTypeEnum.Ollama, Model = "b" }
                    });

                    JsonArray items = await DetailAsync(hub, ct).ConfigureAwait(false);

                    // Another surface (the TUI, a phone through the relay, sync) adds an endpoint after the page loaded.
                    List<EndpointConfig> current = SettingsLoader.LoadEndpoints();
                    current.Add(new EndpointConfig { Name = "gamma", AdapterType = AdapterTypeEnum.Ollama, Model = "g" });
                    SettingsLoader.SaveEndpoints(current);

                    // The dashboard edits alpha and saves the list it loaded.
                    items[0]!["Model"] = "a2";
                    await hub.SendAsync(HttpMethod.Put, "/endpoints", new JsonObject { ["Items"] = items.DeepClone() }.ToJsonString(), ct).ConfigureAwait(false);

                    List<EndpointConfig> after = SettingsLoader.LoadEndpoints();
                    MuxAssert.IsTrue(after.Any(e => e.Name == "gamma"), "the endpoint added meanwhile is kept");
                    MuxAssert.AreEqual("a2", after.Single(e => e.Name == "alpha").Model, "the edit is applied");
                    MuxAssert.AreEqual(3, after.Count, "nothing else appears or disappears");
                }),

                new TestCaseDescriptor(SuiteId, "VsCodeRenameKeepsApiKey", "Renaming an endpoint from VS Code keeps its stored API key and header values", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    SettingsLoader.SaveEndpoints(new List<EndpointConfig>
                    {
                        new EndpointConfig { Name = "claude", AdapterType = AdapterTypeEnum.Anthropic, Model = "c", ApiKey = "sk-stored", Headers = new Dictionary<string, string> { ["X-Team"] = "secret-team" }, IsDefault = true },
                        new EndpointConfig { Name = "other", AdapterType = AdapterTypeEnum.Ollama, Model = "o" }
                    });

                    JsonArray all = await DetailAsync(hub, ct).ConfigureAwait(false);
                    JsonObject existing = (JsonObject)all[0]!;
                    JsonObject edited = (JsonObject)existing.DeepClone();
                    edited["Name"] = "claude-renamed";
                    edited["ApiKey"] = string.Empty;
                    JsonArray next = VsCodeSaveList(all, existing, edited);
                    await hub.SendAsync(HttpMethod.Put, "/endpoints", new JsonObject { ["Items"] = next.DeepClone() }.ToJsonString(), ct).ConfigureAwait(false);

                    List<EndpointConfig> after = SettingsLoader.LoadEndpoints();
                    EndpointConfig renamed = after.Single(e => e.Name == "claude-renamed");
                    MuxAssert.AreEqual("sk-stored", renamed.ApiKey, "the stored key survives the rename");
                    MuxAssert.AreEqual("secret-team", renamed.Headers["X-Team"], "the stored header value survives the rename");
                    MuxAssert.IsFalse(after.Any(e => e.Name == "claude"), "the old name is gone");
                    MuxAssert.AreEqual(2, after.Count, "the rename neither adds nor drops an endpoint");
                }),

                new TestCaseDescriptor(SuiteId, "DashboardDuplicateKeepsApiKey", "Duplicating an endpoint in the dashboard keeps the stored API key and header values", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    SettingsLoader.SaveEndpoints(new List<EndpointConfig>
                    {
                        new EndpointConfig { Name = "gpt", AdapterType = AdapterTypeEnum.OpenAiCompatible, Model = "g", ApiKey = "sk-stored", Headers = new Dictionary<string, string> { ["X-Org"] = "org-secret" }, IsDefault = true }
                    });

                    JsonArray all = await DetailAsync(hub, ct).ConfigureAwait(false);
                    JsonArray list = DashboardDuplicateList(all, 0, "gpt-copy");
                    await hub.SendAsync(HttpMethod.Put, "/endpoints", new JsonObject { ["Items"] = list.DeepClone() }.ToJsonString(), ct).ConfigureAwait(false);

                    List<EndpointConfig> after = SettingsLoader.LoadEndpoints();
                    EndpointConfig source = after.Single(e => e.Name == "gpt");
                    EndpointConfig copy = after.Single(e => e.Name == "gpt-copy");
                    MuxAssert.AreEqual("sk-stored", copy.ApiKey, "the duplicate keeps the stored key");
                    MuxAssert.AreEqual("org-secret", copy.Headers["X-Org"], "the duplicate keeps the stored header value");
                    MuxAssert.AreEqual("sk-stored", source.ApiKey, "the source keeps its key");
                    MuxAssert.IsTrue(source.IsDefault && !copy.IsDefault, "the duplicate is not the default");
                    MuxAssert.IsFalse(string.IsNullOrEmpty(copy.Id), "the duplicate has an id");
                    MuxAssert.AreNotEqual(source.Id, copy.Id, "the duplicate has its own id");
                }),

                InConfig("DesktopImportKeepsHeadersRegionProject", "Importing models in the desktop Endpoints window copies headers, region, project, and auth", (string dir, CancellationToken ct) =>
                {
                    string window = RepositoryRoot.ReadText("src/Mux.Desktop/Views/EndpointsWindow.cs");
                    string onImport = window.Substring(window.IndexOf("private async void OnImport", StringComparison.Ordinal));
                    onImport = onImport.Substring(0, onImport.IndexOf("\n        }\n", StringComparison.Ordinal));
                    MuxAssert.Contains("EndpointModelImport.CreateEndpoints", onImport, "the desktop import uses the shared copy that keeps every field");
                    MuxAssert.DoesNotContain("new EndpointConfig", onImport, "the desktop import does not hand-build endpoints");

                    EndpointConfig source = new EndpointConfig
                    {
                        Id = "ep_source",
                        Name = "vertex",
                        AdapterType = AdapterTypeEnum.Vertex,
                        Model = "gemini-a",
                        Region = "us-central1",
                        Project = "proj-1",
                        ApiKey = "${KEY}",
                        AuthPlacement = AuthPlacementEnum.Header,
                        AuthParameterName = "x-goog-api-key",
                        Headers = new Dictionary<string, string> { ["X-Trace"] = "on" }
                    };

                    EndpointConfig copy = EndpointModelImport.CreateEndpoints(source, new[] { "gemini-b" }, new[] { source }).Single();
                    MuxAssert.AreEqual("on", copy.Headers["X-Trace"], "headers copied");
                    MuxAssert.AreEqual("us-central1", copy.Region, "region copied");
                    MuxAssert.AreEqual("proj-1", copy.Project, "project copied");
                    MuxAssert.AreEqual(AuthPlacementEnum.Header, copy.AuthPlacement, "auth placement copied");
                    MuxAssert.AreEqual("x-goog-api-key", copy.AuthParameterName, "auth parameter copied");
                    MuxAssert.IsNull(copy.Id, "the copy does not reuse the source id");
                    return Task.CompletedTask;
                }),

                InConfig("ParseErrorNeverOverwritesFile", "A save never replaces an endpoints.json that does not parse", (string dir, CancellationToken ct) =>
                {
                    string path = Path.Combine(dir, "endpoints.json");
                    string broken = "{ \"endpoints\": [ { \"name\": \"mine\", \"model\": \"m\" }, ] ,, }";
                    File.WriteAllText(path, broken);

                    // The TUI's safe reader turns the parse error into an empty list and later saves what it has.
                    List<EndpointConfig> seen;
                    try
                    {
                        seen = SettingsLoader.LoadEndpoints();
                    }
                    catch (ConfigFileJsonException)
                    {
                        seen = new List<EndpointConfig>();
                    }

                    seen.Add(new EndpointConfig { Name = "imported", AdapterType = AdapterTypeEnum.Ollama, Model = "x" });
                    MuxAssert.Throws<ConfigFileJsonException>(() => SettingsLoader.SaveEndpoints(seen), "the save is refused");
                    MuxAssert.AreEqual(broken, File.ReadAllText(path), "the user's file is untouched");
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "AgentSidecarCloneKeepsApiKey", "The compaction sidecar endpoint keeps the credentials and provider settings of the active endpoint", (CancellationToken ct) =>
                {
                    EndpointConfig active = new EndpointConfig
                    {
                        Name = "claude",
                        AdapterType = AdapterTypeEnum.Anthropic,
                        Model = "c",
                        ApiKey = "sk-active",
                        Region = "r",
                        Project = "p",
                        ApiVersion = "2024-10-01",
                        AuthPlacement = AuthPlacementEnum.Header,
                        AuthParameterName = "x-key",
                        MaxTokens = 8192,
                        Temperature = 0.9
                    };

                    EndpointConfig sidecar = AgentLoop.CreateSidecarEndpoint(active);
                    MuxAssert.AreEqual("sk-active", sidecar.ApiKey, "api key");
                    MuxAssert.AreEqual("r", sidecar.Region, "region");
                    MuxAssert.AreEqual("p", sidecar.Project, "project");
                    MuxAssert.AreEqual("2024-10-01", sidecar.ApiVersion, "api version");
                    MuxAssert.AreEqual(AuthPlacementEnum.Header, sidecar.AuthPlacement, "auth placement");
                    MuxAssert.AreEqual("x-key", sidecar.AuthParameterName, "auth parameter name");
                    MuxAssert.AreEqual(0.0, sidecar.Temperature, "the sidecar still runs at temperature zero");
                    MuxAssert.AreEqual(2048, sidecar.MaxTokens, "the sidecar still caps output");
                    MuxAssert.IsFalse(sidecar.Quirks!.SupportsTools, "the sidecar still runs without tools");
                    MuxAssert.AreEqual("sk-active", active.ApiKey, "the active endpoint is untouched");
                    MuxAssert.AreEqual(0.9, active.Temperature, "the active endpoint keeps its temperature");
                    return Task.CompletedTask;
                })
            });
        }

        private static TestCaseDescriptor InConfig(string caseId, string displayName, Func<string, CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, caseId, displayName, async (CancellationToken ct) =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux_eploss_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    using (SettingsLoader.PushConfigDirectoryOverride(dir))
                    {
                        await body(dir, ct).ConfigureAwait(false);
                    }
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
            });
        }

        private static async Task<JsonArray> DetailAsync(EndpointTestHub hub, CancellationToken ct)
        {
            string body = await hub.SendAsync(HttpMethod.Get, "/endpoints/detail", null, ct).ConfigureAwait(false);
            return (JsonArray)JsonNode.Parse(body)!["Items"]!;
        }

        private static JsonArray VsCodeSaveList(JsonArray all, JsonObject existing, JsonObject edited)
        {
            string script = "import { buildEndpointSaveList } from " + JsonSerializer.Serialize(new Uri(RepositoryRoot.Combine("src/Mux.VSCode/src/manage/endpointSaveList.ts")).AbsoluteUri) + ";\n"
                + "const all = " + all.ToJsonString() + ";\n"
                + "console.log(JSON.stringify(buildEndpointSaveList(all, all[0], " + edited.ToJsonString() + ")));\n";
            string? output = NodeScripts.RunModule(script, minimumMajor: 23);
            if (output != null) return (JsonArray)JsonNode.Parse(output)!;

            // Without a node that runs TypeScript, mirror src/Mux.VSCode/src/manage/endpointSaveList.ts.
            JsonArray next = new JsonArray();
            foreach (JsonNode? item in all)
            {
                if (item != null && !SameEndpoint(item, existing)) next.Add(item.DeepClone());
            }

            if (existing["Id"] != null) edited["Id"] = existing["Id"]!.DeepClone();
            next.Add(edited.DeepClone());
            return next;
        }

        private static JsonArray DashboardDuplicateList(JsonArray all, int index, string newName)
        {
            if (NodeScripts.IsAvailable())
            {
                // The form returns only its fields (collectForm), so v carries no id of its own.
                string html = DashboardPage.Render(null, "9.9.9-test");
                string script = NodeScripts.Line(html, "function dupOf(") + "\n" + NodeScripts.Line(html, "function epSaveList(") + "\n"
                    + "var ep = " + all.ToJsonString() + ";\n"
                    + "var e = dupOf(ep[" + index + "], 'Name');\n"
                    + "var v = {}; Object.keys(e).forEach(function (k) { if (k !== 'Id' && k !== 'Headers') v[k] = e[k]; });\n"
                    + "v.Name = " + JsonSerializer.Serialize(newName) + "; v.ApiKey = ''; v.Headers = (e.Headers || []).map(function (h) { return { Key: h.Key, Value: '' }; });\n"
                    + "console.log(JSON.stringify(epSaveList(ep, -1, e, v)));\n";
                return (JsonArray)JsonNode.Parse(NodeScripts.RunScript(script)!)!;
            }

            // Without node, mirror dupOf and epSaveList from DashboardTemplate.cs.
            JsonObject copy = (JsonObject)all[index]!.DeepClone();
            copy["Name"] = newName;
            copy["IsDefault"] = false;
            copy["ApiKey"] = string.Empty;
            copy.Remove("ApiKeySet");
            JsonArray list = (JsonArray)all.DeepClone();
            list.Add(copy);
            return list;
        }

        private static bool SameEndpoint(JsonNode item, JsonObject existing)
        {
            string? itemId = item["Id"]?.GetValue<string>();
            string? existingId = existing["Id"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(itemId) && !string.IsNullOrEmpty(existingId)) return itemId == existingId;
            return item["Name"]?.GetValue<string>() == existing["Name"]?.GetValue<string>();
        }
    }
}
