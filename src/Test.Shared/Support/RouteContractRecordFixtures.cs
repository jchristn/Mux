namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Route contract fixtures for the record routes (endpoints, sessions, configuration records, palettes, MCP
    /// servers, memories, skills, keybindings, the prompt catalog, pricing): each builds one valid call to its
    /// operation, creating the record the call addresses first. See <see cref="RouteContractFixtures"/>.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class RouteContractRecordFixtures
    {
        #region Public-Methods

        /// <summary>
        /// Add this class's fixtures.
        /// </summary>
        /// <param name="f">The fixtures by operation id.</param>
        public static void Add(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            AddEndpoints(f);
            AddSessions(f);
            AddConfigRecords(f);
            AddPalettesAndSearch(f);
            AddWorkspaceRecords(f);
        }

        #endregion

        #region Private-Methods

        private static RouteContractCall Call()
        {
            return new RouteContractCall();
        }

        private static string Q(string value)
        {
            return RouteContractContext.Quote(value);
        }

        private static void AddEndpoints(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["createEndpoint"] = (c, ct) => Task.FromResult(Call().WithBody("{\"name\":" + Q(c.Unique("ep")) + ",\"adapterType\":\"openai\",\"baseUrl\":" + Q(c.ModelBaseUrl) + ",\"model\":\"gpt-4o\"}"));
            f["importEndpointModels"] = async (c, ct) => Call().WithBody("{\"source\":" + Q(await c.EndpointAsync(ct).ConfigureAwait(false)) + ",\"models\":[" + Q(c.Unique("model")) + "]}");
            f["getEndpoint"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false));
            f["patchEndpoint"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false)).WithBody("{\"model\":\"gpt-4.1\",\"temperature\":0.3}");
            f["deleteEndpoint"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false));
            f["renameEndpoint"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false)).WithBody("{\"name\":" + Q(c.Unique("renamed")) + "}");
            f["setDefaultEndpoint"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false));
            f["duplicateEndpoint"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false)).WithBody("{\"name\":" + Q(c.Unique("copy")) + "}");
            f["loadEndpointModel"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false));
            f["listEndpointModels"] = async (c, ct) => Call().Path("id", await c.EndpointAsync(ct).ConfigureAwait(false));
        }

        private static void AddSessions(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["listSessions"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["createSession"] = (c, ct) => Task.FromResult(Call().WithBody("{\"title\":\"contract\",\"endpointName\":\"none\",\"model\":\"gpt-4o\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}]}"));
            f["deleteSessions"] = async (c, ct) => Call().WithBody("{\"ids\":[" + Q(await c.SessionAsync(ct).ConfigureAwait(false)) + "]}");
            f["getSession"] = async (c, ct) => Call().Path("id", await c.SessionAsync(ct).ConfigureAwait(false));
            f["replaceSession"] = async (c, ct) => Call().Path("id", await c.SessionAsync(ct).ConfigureAwait(false)).WithBody("{\"title\":\"renamed\",\"endpointName\":\"none\",\"model\":\"gpt-4o\",\"messages\":[{\"role\":\"user\",\"content\":\"hello again\"}]}");
            f["deleteSession"] = async (c, ct) => Call().Path("id", await c.SessionAsync(ct).ConfigureAwait(false));
            f["updateSessionMetadata"] = async (c, ct) => Call().Path("id", await c.SessionAsync(ct).ConfigureAwait(false)).WithBody("{\"addLabels\":[\"wip\"],\"setTags\":[{\"key\":\"ticket\",\"value\":\"MUX-1\"}]}");
            f["exportSession"] = async (c, ct) => Call().Path("id", await c.SessionAsync(ct).ConfigureAwait(false));
            f["compactSession"] = async (c, ct) => Call().Path("id", await c.SessionAsync(ct).ConfigureAwait(false)).WithBody("{}");
            f["retrySession"] = async (c, ct) => Call().Path("id", await c.SessionAsync(ct).ConfigureAwait(false)).WithBody("{\"prompt\":\"hello again\"}");
        }

        private static void AddConfigRecords(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            Record(f, "PromptProfile", "/prompts", c => "{\"name\":" + Q(c.Unique("prompt")) + ",\"systemPrompt\":\"Be brief.\"}");
            f["activatePromptProfile"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/prompts", "{\"name\":" + Q(c.Unique("prompt")) + ",\"systemPrompt\":\"Be brief.\"}", ct).ConfigureAwait(false));
            Record(f, "Subagent", "/subagents", c => "{\"name\":" + Q(c.Unique("agent")) + ",\"description\":\"Reads code.\",\"systemPrompt\":\"Read only.\"}");
            Record(f, "Hook", "/hooks", c => "{\"name\":" + Q(c.Unique("hook")) + ",\"event\":\"session-start\",\"command\":\"echo\",\"args\":[\"started\"]}");
            Record(f, "CustomCommand", "/commands", c => "{\"name\":" + Q(c.Unique("cmd")) + ",\"description\":\"Echo\",\"command\":\"echo\",\"args\":[\"hi\"]}");
            Record(f, "McpServer", "/mcp-servers", c => McpServer(c));
            f["validateMcpServer"] = (c, ct) => Task.FromResult(Call().WithBody("{\"server\":" + McpServer(c) + ",\"timeoutSeconds\":2}"));
            f["importMcpServers"] = (c, ct) => Task.FromResult(Call().WithBody("{\"sources\":[\"cursor\"],\"dryRun\":true}"));
            f["validateSavedMcpServer"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/mcp-servers", McpServer(c), ct).ConfigureAwait(false)).WithBody("{\"timeoutSeconds\":2}");
        }

        private static void AddPalettesAndSearch(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["createPalette"] = (c, ct) => Task.FromResult(Call().WithBody(Palette(c)));
            f["setActivePalette"] = (c, ct) => Task.FromResult(Call().WithBody("{\"id\":\"system\"}"));
            f["getPalette"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/palettes", Palette(c), ct).ConfigureAwait(false));
            f["replacePalette"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/palettes", Palette(c), ct).ConfigureAwait(false)).WithBody("{\"name\":\"Contract renamed\",\"dark\":false,\"base\":\"midnight\",\"colors\":{\"accent\":\"#112233\"}}");
            f["deletePalette"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/palettes", Palette(c), ct).ConfigureAwait(false));

            f["putSearchSettings"] = (c, ct) => Task.FromResult(Call().WithBody("{\"enabled\":true,\"allowFallback\":false}"));
            f["createSearchProvider"] = (c, ct) => Task.FromResult(Call().WithBody(SearchProvider(c)));
            f["getSearchProvider"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/search/providers", SearchProvider(c), ct).ConfigureAwait(false));
            f["replaceSearchProvider"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/search/providers", SearchProvider(c), ct).ConfigureAwait(false)).WithBody(SearchProvider(c));
            f["deleteSearchProvider"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/search/providers", SearchProvider(c), ct).ConfigureAwait(false));
            f["setDefaultSearchProvider"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/search/providers", SearchProvider(c), ct).ConfigureAwait(false));
        }

        private static void AddWorkspaceRecords(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f)
        {
            f["listMemories"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["getMemorySettings"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["createMemory"] = (c, ct) => Task.FromResult(Call().WithBody(Memory(c)));
            f["getMemory"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/memories", Memory(c), ct).ConfigureAwait(false)).WithQuery(c.WorkspaceQuery + "&scope=project");
            f["replaceMemory"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/memories", Memory(c), ct).ConfigureAwait(false)).WithQuery(c.WorkspaceQuery + "&scope=project").WithBody("{\"description\":\"Updated\",\"content\":\"Updated text.\"}");
            f["deleteMemory"] = async (c, ct) => Call().Path("id", await c.CreateAsync("/memories", Memory(c), ct).ConfigureAwait(false)).WithQuery(c.WorkspaceQuery + "&scope=project");

            f["listSkills"] = (c, ct) => Task.FromResult(Call().WithQuery(c.WorkspaceQuery));
            f["createSkill"] = (c, ct) => Task.FromResult(Call().WithBody(Skill(c.Unique("skill"))));
            f["getSkill"] = async (c, ct) => Call().Path("id", await SkillAsync(c, ct).ConfigureAwait(false));
            f["replaceSkill"] = async (c, ct) =>
            {
                string id = await SkillAsync(c, ct).ConfigureAwait(false);
                return Call().Path("id", id).WithBody(Skill(id));
            };
            f["deleteSkill"] = async (c, ct) => Call().Path("id", await SkillAsync(c, ct).ConfigureAwait(false));
            f["setSkillEnabled"] = async (c, ct) => Call().Path("id", await SkillAsync(c, ct).ConfigureAwait(false)).WithBody("{\"enabled\":false}");
            f["setSkillCategory"] = async (c, ct) => Call().Path("id", await SkillAsync(c, ct).ConfigureAwait(false)).WithBody("{\"category\":\"workflow\"}");
            f["expandSkill"] = async (c, ct) => Call().WithBody("{\"input\":" + Q("/" + await SkillAsync(c, ct).ConfigureAwait(false) + " main") + ",\"workingDirectory\":" + Q(c.Workspace) + "}");
            f["getSkillPack"] = async (c, ct) => Call().Path("id", await FirstAsync(c, "/skill-packs", "id", ct).ConfigureAwait(false));
            f["installSkillPack"] = async (c, ct) => Call().Path("id", await FirstAsync(c, "/skill-packs", "id", ct).ConfigureAwait(false)).WithBody("{}");
            f["uninstallSkillPack"] = async (c, ct) => Call().Path("id", await FirstAsync(c, "/skill-packs", "id", ct).ConfigureAwait(false)).WithBody("{}");

            f["setKeybinding"] = async (c, ct) =>
            {
                string command = await FirstAsync(c, "/keybindings/commands", "commandId", ct).ConfigureAwait(false);
                return Call().Path("commandId", command).WithBody("{\"commandId\":" + Q(command) + ",\"chord\":\"Ctrl+Alt+K\"}");
            };
            f["resetKeybinding"] = async (c, ct) =>
            {
                string command = await FirstAsync(c, "/keybindings/commands", "commandId", ct).ConfigureAwait(false);
                await c.SendAsync(HttpMethod.Put, "/keybindings/" + Uri.EscapeDataString(command), "{\"commandId\":" + Q(command) + ",\"chord\":\"Ctrl+Alt+J\"}", ct).ConfigureAwait(false);
                return Call().Path("commandId", command);
            };

            f["getPromptCatalogEntry"] = async (c, ct) => Call().Path("key", await FirstAsync(c, "/prompt-catalog", "key", ct).ConfigureAwait(false));
            f["setPromptOverride"] = async (c, ct) => Call().Path("key", await FirstAsync(c, "/prompt-catalog", "key", ct).ConfigureAwait(false)).WithBody("{\"content\":\"Summarize briefly.\"}");
            f["resetPromptOverride"] = async (c, ct) =>
            {
                string key = await FirstAsync(c, "/prompt-catalog", "key", ct).ConfigureAwait(false);
                await c.SendAsync(HttpMethod.Put, "/prompt-catalog/" + Uri.EscapeDataString(key), "{\"content\":\"Summarize briefly.\"}", ct).ConfigureAwait(false);
                return Call().Path("key", key);
            };

            f["getModelPricing"] = async (c, ct) => Call().Path("modelId", await PricingAsync(c, ct).ConfigureAwait(false));
            f["setModelPricing"] = (c, ct) =>
            {
                string model = c.Unique("model");
                return Task.FromResult(Call().Path("modelId", model).WithBody(Pricing(model)));
            };
            f["deleteModelPricing"] = async (c, ct) => Call().Path("modelId", await PricingAsync(c, ct).ConfigureAwait(false));
            f["setPricingSource"] = (c, ct) => Task.FromResult(Call().WithBody("{\"source\":\"file\",\"refresh\":false}"));
        }

        private static void Record(Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> f, string noun, string collection, Func<RouteContractContext, string> body)
        {
            f["create" + noun] = (c, ct) => Task.FromResult(Call().WithBody(body(c)));
            f["get" + noun] = async (c, ct) => Call().Path("id", await c.CreateAsync(collection, body(c), ct).ConfigureAwait(false));
            f["replace" + noun] = async (c, ct) => Call().Path("id", await c.CreateAsync(collection, body(c), ct).ConfigureAwait(false)).WithBody(body(c));
            f["delete" + noun] = async (c, ct) => Call().Path("id", await c.CreateAsync(collection, body(c), ct).ConfigureAwait(false));
        }

        private static string McpServer(RouteContractContext c)
        {
            return "{\"name\":" + Q(c.Unique("mcp")) + ",\"transport\":\"http\",\"url\":" + Q(RouteContractFixtures.ClosedLoopbackUrl()) + ",\"mcpPath\":\"/mcp\",\"authType\":\"none\"}";
        }

        private static string Palette(RouteContractContext c)
        {
            return "{\"id\":" + Q(c.Unique("contract-palette")) + ",\"name\":\"Contract\",\"dark\":true,\"base\":\"midnight\",\"colors\":{\"accent\":\"#336699\"}}";
        }

        private static string SearchProvider(RouteContractContext c)
        {
            return "{\"name\":" + Q(c.Unique("search")) + ",\"providerType\":\"tavily\",\"apiKey\":\"tvly-contract\",\"enabled\":true,\"timeoutMs\":5000}";
        }

        private static string Memory(RouteContractContext c)
        {
            return "{\"name\":" + Q(c.Unique("memory")) + ",\"description\":\"Run the tests\",\"content\":\"Run the tests with dotnet test.\",\"scope\":\"project\",\"workingDirectory\":" + Q(c.Workspace) + "}";
        }

        private static string Skill(string name)
        {
            return "{\"name\":" + Q(name) + ",\"body\":" + Q("---\nname: " + name + "\ndescription: A contract test skill.\n---\n\nSay hello to $ARGUMENTS.\n") + "}";
        }

        private static string Pricing(string model)
        {
            return "{\"modelId\":" + Q(model) + ",\"inputPerMTok\":1.5,\"cachedInputPerMTok\":0.5,\"outputPerMTok\":6}";
        }

        private static async Task<string> SkillAsync(RouteContractContext c, CancellationToken ct)
        {
            return await c.CreateAsync("/skills", Skill(c.Unique("skill")), ct).ConfigureAwait(false);
        }

        private static async Task<string> PricingAsync(RouteContractContext c, CancellationToken ct)
        {
            string model = c.Unique("model");
            await c.SendAsync(HttpMethod.Put, "/pricing/models/" + Uri.EscapeDataString(model), Pricing(model), ct).ConfigureAwait(false);
            return model;
        }

        private static async Task<string> FirstAsync(RouteContractContext c, string collection, string field, CancellationToken ct)
        {
            JsonElement page = await c.SendAsync(HttpMethod.Get, collection, null, ct).ConfigureAwait(false);
            JsonElement items = page.ValueKind == JsonValueKind.Array ? page : page.GetProperty("items");
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (item.TryGetProperty("editable", out JsonElement editable) && editable.ValueKind == JsonValueKind.False) continue;
                string? value = item.GetProperty(field).GetString();
                if (!String.IsNullOrEmpty(value)) return value;
            }

            throw new AssertionFailedException(collection + " listed nothing to address");
        }

        #endregion
    }
}
