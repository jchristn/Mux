namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.McpImport;
    using Mux.Server.Routes;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// <c>GET /v3.0/api/mcp/import/candidates</c> and <c>POST /v3.0/api/mcp/import</c> against a local server whose
    /// import environment is a fixture machine: listing, masking, project directories, importing, consent, and errors.
    /// </summary>
    public static class McpImportRoutesSuite
    {
        private const string SuiteId = "McpImportRoutes";
        private const string Key = "mux_import_routes_key";
        private const string Candidates = "/v3.0/api/mcp/import/candidates";
        private const string Import = "/v3.0/api/mcp/import";
        private static readonly string Secret = "ghp_" + new string('R', 18) + "p0o9i8u7y6t5r4e3w2";

        /// <summary>
        /// Build the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "MCP import: REST routes",
                new List<TestCaseDescriptor>
                {
                    Case("CandidatesListAndMask", "GET candidates lists sources and servers, with secrets named but never returned", (fx, f, ct) => Run(async () =>
                    {
                        fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"gh\":{\"command\":\"npx\",\"env\":{\"GITHUB_TOKEN\":\"" + Secret + "\"}},"
                            + "\"web\":{\"url\":\"https://w.example.com/mcp\",\"headers\":{\"Authorization\":\"Bearer " + Secret + "\"}},\"old\":{\"url\":\"https://o.example.com/sse\",\"type\":\"sse\"}}}");
                        AdminApiResult r = await AdminApi.CallAsync(f, HttpMethod.Get, Candidates, null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(200, r.Status, "status");
                        MuxAssert.DoesNotContain(Secret, r.Text, "no secret in the response");
                        JsonElement[] candidates = r.Body.GetProperty("candidates").EnumerateArray().ToArray();
                        MuxAssert.AreEqual(3, candidates.Length, "three candidates");
                        JsonElement gh = candidates.Single(c => c.GetProperty("name").GetString() == "gh");
                        MuxAssert.AreEqual("GITHUB_TOKEN=${GITHUB_TOKEN}", gh.GetProperty("server").GetProperty("env")[0].GetString(), "env reference");
                        MuxAssert.AreEqual("${GITHUB_TOKEN}", gh.GetProperty("secrets")[0].GetProperty("reference").GetString(), "secret described");
                        JsonElement web = candidates.Single(c => c.GetProperty("name").GetString() == "web");
                        MuxAssert.AreEqual("bearer", web.GetProperty("server").GetProperty("authType").GetString(), "bearer");
                        MuxAssert.IsTrue(web.GetProperty("server").GetProperty("authSecretSet").GetBoolean(), "secret set flag");
                        JsonElement old = candidates.Single(c => c.GetProperty("name").GetString() == "old");
                        MuxAssert.AreEqual("unsupported", old.GetProperty("status").GetString(), "status");
                        MuxAssert.AreEqual("sse-unsupported", old.GetProperty("reasonCode").GetString(), "reason");
                        MuxAssert.IsFalse(old.GetProperty("importable").GetBoolean(), "not importable");
                        JsonElement cursor = r.Body.GetProperty("sources").EnumerateArray().Single(s => s.GetProperty("source").GetString() == "cursor");
                        MuxAssert.IsTrue(cursor.GetProperty("exists").GetBoolean(), "exists");
                        MuxAssert.AreEqual(2, cursor.GetProperty("importableCount").GetInt32(), "importable count");
                        MuxAssert.IsTrue(!r.Body.TryGetProperty("projectDirectory", out JsonElement project) || project.ValueKind == JsonValueKind.Null, "no project");
                        MuxAssert.AreEqual(0, fx.Servers().Count, "listing changes nothing");
                    })),

                    Case("CandidatesProjectDirectory", "projectDirectory adds project files; relative or missing directories are 400", (fx, f, ct) => Run(async () =>
                    {
                        fx.WriteProject(".mcp.json", "{\"mcpServers\":{\"proj\":{\"command\":\"p\"}}}");
                        AdminApiResult r = await AdminApi.CallAsync(f, HttpMethod.Get, Candidates + "?projectDirectory=" + Uri.EscapeDataString(fx.Project), null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(200, r.Status, "status");
                        MuxAssert.AreEqual(fx.Project, r.Body.GetProperty("projectDirectory").GetString(), "echoed");
                        JsonElement proj = r.Body.GetProperty("candidates").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "proj");
                        MuxAssert.AreEqual("project", proj.GetProperty("scope").GetString(), "project scope");
                        MuxAssert.AreEqual("claude-code:project", proj.GetProperty("sourceKey").GetString(), "source key");
                        AdminApiResult relative = await AdminApi.CallAsync(f, HttpMethod.Get, Candidates + "?projectDirectory=relative/dir", null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, relative.Status, "relative");
                        AdminApiResult missing = await AdminApi.CallAsync(f, HttpMethod.Get, Candidates + "?projectDirectory=" + Uri.EscapeDataString(Path.Combine(fx.Root, "nope")), null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, missing.Status, "missing");
                    })),

                    Case("ImportBySource", "POST import with sources saves new servers with references and remembers the answer", (fx, f, ct) => Run(async () =>
                    {
                        fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"gh\":{\"command\":\"npx\",\"env\":{\"GITHUB_TOKEN\":\"" + Secret + "\"}}}}");
                        AdminApiResult r = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"cursor\"]}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(200, r.Status, "status");
                        MuxAssert.AreEqual("gh", r.Body.GetProperty("imported")[0].GetProperty("name").GetString(), "imported");
                        MuxAssert.IsFalse(r.Body.GetProperty("dryRun").GetBoolean(), "not dry");
                        MuxAssert.DoesNotContain(Secret, r.Text, "no secret in the response");
                        MuxAssert.AreEqual("${GITHUB_TOKEN}", fx.Server("gh")!.Env["GITHUB_TOKEN"], "reference saved");
                        MuxAssert.Contains("accepted", fx.ConsentText(), "remembered");
                        AdminApiResult list = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/mcp-servers", null, ct).ConfigureAwait(false);
                        MuxAssert.Contains("\"gh\"", list.Text, "visible through the MCP servers route");
                    })),

                    Case("ImportCandidatesWithSecrets", "POST import with candidates and includeSecrets copies only the consented secrets", (fx, f, ct) => Run(async () =>
                    {
                        fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"a\":{\"command\":\"a\",\"env\":{\"API_KEY\":\"" + Secret + "\"}},\"b\":{\"command\":\"b\",\"env\":{\"API_KEY\":\"" + Secret + "\"}},\"c\":{\"command\":\"c\"}}}");
                        string body = "{\"candidates\":[\"cursor:user:a\",\"cursor:user:b\"],\"includeSecrets\":[\"cursor:user:a\"]}";
                        AdminApiResult r = await AdminApi.CallAsync(f, HttpMethod.Post, Import, body, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(200, r.Status, "status");
                        MuxAssert.AreEqual(2, r.Body.GetProperty("imported").GetArrayLength(), "two");
                        MuxAssert.DoesNotContain(Secret, r.Text, "response never carries the secret");
                        MuxAssert.AreEqual(Secret, fx.Server("a")!.Env["API_KEY"], "consented copy");
                        MuxAssert.AreEqual("${API_KEY}", fx.Server("b")!.Env["API_KEY"], "reference");
                        MuxAssert.IsNull(fx.Server("c"), "unlisted not imported");
                    })),

                    Case("ImportDryRunAndDecline", "dryRun saves nothing; decline is remembered and shown by the next listing", (fx, f, ct) => Run(async () =>
                    {
                        fx.WriteHome(".cursor/mcp.json", "{\"mcpServers\":{\"d\":{\"command\":\"d\"}}}");
                        fx.WriteHome(".gemini/settings.json", "{\"mcpServers\":{\"g\":{\"command\":\"g\"}}}");
                        AdminApiResult dry = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"cursor\"],\"dryRun\":true}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(200, dry.Status, "dry status");
                        MuxAssert.IsTrue(dry.Body.GetProperty("dryRun").GetBoolean(), "dry flag");
                        MuxAssert.AreEqual(0, fx.Servers().Count, "nothing saved");
                        AdminApiResult decline = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"decline\":[\"gemini\"]}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("gemini:user", decline.Body.GetProperty("declined")[0].GetString(), "declined");
                        AdminApiResult list = await AdminApi.CallAsync(f, HttpMethod.Get, Candidates, null, ct).ConfigureAwait(false);
                        JsonElement gemini = list.Body.GetProperty("sources").EnumerateArray().Single(s => s.GetProperty("source").GetString() == "gemini");
                        MuxAssert.AreEqual("declined", gemini.GetProperty("decision").GetString(), "decision");
                        AdminApiResult quiet = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"cursor\"],\"remember\":false}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(200, quiet.Status, "remember false");
                        MuxAssert.DoesNotContain("accepted", fx.ConsentText(), "not remembered");
                    })),

                    Case("ImportProjectInBody", "A project file is imported only when named, with projectDirectory in the body", (fx, f, ct) => Run(async () =>
                    {
                        fx.WriteProject(".cursor/mcp.json", "{\"mcpServers\":{\"pc\":{\"command\":\"pc\"}}}");
                        string dir = JsonSerializer.Serialize(fx.Project);
                        AdminApiResult bare = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"cursor\"],\"projectDirectory\":" + dir + "}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(0, bare.Body.GetProperty("imported").GetArrayLength(), "bare id is user only");
                        AdminApiResult named = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"cursor:project\"],\"projectDirectory\":" + dir + "}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(1, named.Body.GetProperty("imported").GetArrayLength(), "named project");
                        MuxAssert.IsNotNull(fx.Server("pc"), "saved");
                    })),

                    Case("ImportValidation", "Empty requests, unknown sources, unknown candidates, and bad directories are 400", (fx, f, ct) => Run(async () =>
                    {
                        AdminApiResult empty = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, empty.Status, "empty");
                        MuxAssert.Contains("sources", empty.Text, "names the field");
                        MuxAssert.AreEqual(400, (await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"notepad\"]}", ct).ConfigureAwait(false)).Status, "unknown source");
                        AdminApiResult ghost = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"candidates\":[\"cursor:user:ghost\"]}", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, ghost.Status, "unknown candidate");
                        MuxAssert.Contains("candidates", ghost.Text, "candidates field");
                        MuxAssert.AreEqual(400, (await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"cursor\"],\"projectDirectory\":\"rel\"}", ct).ConfigureAwait(false)).Status, "relative directory");
                        MuxAssert.AreEqual(400, (await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":\"cursor\"}", ct).ConfigureAwait(false)).Status, "wrong type");
                    })),

                    Case("RequiresAuth", "Both routes require the API key", (fx, f, ct) => Run(async () =>
                    {
                        AdminApiResult get = await AdminApi.CallAsync(f, HttpMethod.Get, Candidates, null, null, null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(401, get.Status, "GET");
                        AdminApiResult post = await AdminApi.CallAsync(f, HttpMethod.Post, Import, "{\"sources\":[\"cursor\"]}", null, null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(401, post.Status, "POST");
                    })),

                    Case("OpenApiDocumented", "Both operations are in /openapi.json with their schemas", (fx, f, ct) => Run(async () =>
                    {
                        AdminApiResult doc = await AdminApi.CallAsync(f, HttpMethod.Get, "/openapi.json", null, null, null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(200, doc.Status, "status");
                        MuxAssert.AreEqual("listMcpImportCandidates", doc.Body.GetProperty("paths").GetProperty(Candidates).GetProperty("get").GetProperty("operationId").GetString(), "GET operation");
                        MuxAssert.AreEqual("importMcpServers", doc.Body.GetProperty("paths").GetProperty(Import).GetProperty("post").GetProperty("operationId").GetString(), "POST operation");
                        JsonElement schemas = doc.Body.GetProperty("components").GetProperty("schemas");
                        foreach (string name in new string[] { "McpImportCandidateDto", "McpImportCandidatesResponseDto", "McpImportRequestDto", "McpImportResponseDto", "McpImportSecret", "McpImportSourceReport" })
                        {
                            MuxAssert.IsTrue(schemas.TryGetProperty(name, out _), "schema " + name);
                        }
                    })),
                });
        }

        private static Task Run(Func<Task> body)
        {
            return body();
        }

        private static TestCaseDescriptor Case(string id, string name, Func<McpImportFixture, LocalServerFixture, CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, async (CancellationToken ct) =>
            {
                Func<string?, McpImportEnvironment> previous = McpImportRoutes.EnvironmentFactory;
                try
                {
                    using (LocalServerFixture f = LocalServerFixture.Start(Key))
                    using (McpImportFixture fx = new McpImportFixture(McpImportPlatformEnum.MacOS, f.ConfigDirectory))
                    {
                        McpImportRoutes.EnvironmentFactory = fx.Factory();
                        await body(fx, f, ct).ConfigureAwait(false);
                    }
                }
                finally
                {
                    McpImportRoutes.EnvironmentFactory = previous;
                }
            });
        }
    }
}
