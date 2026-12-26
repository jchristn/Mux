namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Http;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Server;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite that boots a real <see cref="MuxServer"/> on an ephemeral loopback port and exercises
    /// the health, endpoints, auth, and default-route behavior over HTTP.
    /// </summary>
    public static class MuxServerRouteSuite
    {
        /// <summary>
        /// Builds the server-route suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                "MuxServerRoutes",
                "Live MuxServer health, endpoints, auth, and 404 behavior",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor("MuxServerRoutes", "HealthEndpointsAuthAnd404", "Health, endpoints, auth gating, and 404 all behave", (CancellationToken ct) =>
                    {
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));

                        RestServerSettings rest = new RestServerSettings
                        {
                            Hostname = "127.0.0.1",
                            ApiKey = "testkey123"
                        };

                        List<EndpointConfig> endpoints = new List<EndpointConfig>
                        {
                            new EndpointConfig { Name = "unit-ollama", AdapterType = AdapterTypeEnum.Ollama, BaseUrl = "http://127.0.0.1:11434", Model = "gemma3:4b", IsDefault = true }
                        };

                        // Bind can lose a race between choosing a free port and the server actually claiming it
                        // (another process may grab the port in that window). Retry on a fresh port so the test
                        // is deterministic rather than flaky.
                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try
                            {
                                candidate.Start();
                                server = candidate;
                            }
                            catch (Exception)
                            {
                                candidate.Dispose();
                                Thread.Sleep(50);
                            }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");
                        string baseUrl = "http://127.0.0.1:" + port;

                        try
                        {
                            using HttpClient http = new HttpClient();
                            http.Timeout = TimeSpan.FromSeconds(5);

                            // Health (anonymous), with a short readiness retry.
                            string healthBody = string.Empty;
                            int healthStatus = 0;
                            for (int attempt = 0; attempt < 20; attempt++)
                            {
                                try
                                {
                                    HttpResponseMessage r = http.GetAsync(baseUrl + "/v3.0/api/health").GetAwaiter().GetResult();
                                    healthStatus = (int)r.StatusCode;
                                    healthBody = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                                    break;
                                }
                                catch (Exception)
                                {
                                    Thread.Sleep(100);
                                }
                            }

                            MuxAssert.AreEqual(200, healthStatus, "HealthStatus");
                            MuxAssert.Contains("healthy", healthBody, "HealthBody");
                            MuxAssert.Contains("9.9.9-test", healthBody, "HealthVersion");
                            MuxAssert.Contains("\"apiVersion\":3", healthBody, "HealthApiVersion");

                            // Endpoints without a key -> 401.
                            HttpResponseMessage noKey = http.GetAsync(baseUrl + "/v3.0/api/endpoints").GetAwaiter().GetResult();
                            MuxAssert.AreEqual(401, (int)noKey.StatusCode, "EndpointsNoKeyStatus");

                            // Endpoints with the key -> 200 and the endpoint name.
                            using HttpRequestMessage keyed = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/endpoints");
                            keyed.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage withKey = http.SendAsync(keyed).GetAwaiter().GetResult();
                            string endpointsBody = withKey.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)withKey.StatusCode, "EndpointsKeyStatus");
                            MuxAssert.Contains("unit-ollama", endpointsBody, "EndpointsBody");

                            // Unknown route -> 404.
                            HttpResponseMessage notFound = http.GetAsync(baseUrl + "/no-such-route").GetAwaiter().GetResult();
                            MuxAssert.AreEqual(404, (int)notFound.StatusCode, "NotFoundStatus");

                            // Dashboard is served as HTML (anonymous).
                            HttpResponseMessage dash = http.GetAsync(baseUrl + "/dashboard").GetAwaiter().GetResult();
                            string dashBody = dash.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)dash.StatusCode, "DashboardStatus");
                            MuxAssert.Contains("<meta name=\"mux-base-path\"", dashBody, "DashboardBody");

                            // Settings (authed) returns the masked DTO.
                            using HttpRequestMessage settingsReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/settings");
                            settingsReq.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage settingsRes = http.SendAsync(settingsReq).GetAwaiter().GetResult();
                            string settingsBody = settingsRes.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)settingsRes.StatusCode, "SettingsStatus");
                            MuxAssert.Contains("defaultApprovalPolicy", settingsBody, "SettingsBody");

                            // Chat against an unknown endpoint -> 404 (routing + parsing without a live model).
                            using HttpRequestMessage chatReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/chat");
                            chatReq.Headers.Add("Authorization", "Bearer testkey123");
                            chatReq.Content = new StringContent("{\"endpoint\":\"nope\",\"messages\":[{\"role\":\"user\",\"content\":\"hi\"}]}", System.Text.Encoding.UTF8, "application/json");
                            HttpResponseMessage chatRes = http.SendAsync(chatReq).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(404, (int)chatRes.StatusCode, "ChatUnknownEndpointStatus");

                            // Upsert a session carrying an assistant tool call + a tool result, then read it back
                            // via detail: the tool-call structure must survive the web round trip (not flatten to
                            // role+content), so a tool-using transcript is portable through the web surface.
                            string upsertBody =
                                "{\"id\":\"toolsess\",\"endpointName\":\"unit-ollama\",\"model\":\"gemma3:4b\",\"messages\":[" +
                                "{\"role\":\"user\",\"content\":\"list files\"}," +
                                "{\"role\":\"assistant\",\"content\":\"\",\"model\":\"original-model\",\"stats\":{\"ttftMs\":123,\"streamingMs\":456,\"totalMs\":579,\"inputTokens\":10,\"outputTokens\":20,\"totalTokens\":30},\"toolCalls\":[{\"id\":\"tc1\",\"name\":\"glob\",\"arguments\":\"{\\\"pattern\\\":\\\"*\\\"}\"}]}," +
                                "{\"role\":\"tool\",\"content\":\"a.txt\",\"toolCallId\":\"tc1\"}," +
                                "{\"role\":\"system\",\"content\":\"Switched to endpoint unit (gemma)\",\"displayOnly\":true}]}";
                            using HttpRequestMessage putReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/sessions");
                            putReq.Headers.Add("Authorization", "Bearer testkey123");
                            putReq.Content = new StringContent(upsertBody, System.Text.Encoding.UTF8, "application/json");
                            HttpResponseMessage putRes = http.SendAsync(putReq).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(201, (int)putRes.StatusCode, "SessionCreateStatus");

                            using HttpRequestMessage detailReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/sessions/toolsess");
                            detailReq.Headers.Add("Authorization", "Bearer testkey123");
                            HttpResponseMessage detailRes = http.SendAsync(detailReq).GetAwaiter().GetResult();
                            string detailBody = detailRes.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)detailRes.StatusCode, "SessionDetailStatus");
                            MuxAssert.Contains("tc1", detailBody, "tool call id round-trips");
                            MuxAssert.Contains("glob", detailBody, "tool name round-trips");
                            MuxAssert.Contains("toolCallId", detailBody, "tool result id round-trips");
                            MuxAssert.Contains("original-model", detailBody, "per-response model round-trips");
                            using (System.Text.Json.JsonDocument telemetryDetail = System.Text.Json.JsonDocument.Parse(detailBody))
                            {
                                System.Text.Json.JsonElement response = telemetryDetail.RootElement.GetProperty("messages")[1];
                                MuxAssert.IsTrue(telemetryDetail.RootElement.GetProperty("messages")[3].GetProperty("displayOnly").GetBoolean(), "model-switch marker persists through session API");
                                MuxAssert.AreEqual(579L, response.GetProperty("stats").GetProperty("totalMs").GetInt64(), "timing persists through session API");
                                MuxAssert.AreEqual(30, response.GetProperty("stats").GetProperty("totalTokens").GetInt32(), "tokens persist through session API");
                            }

                            // Metadata endpoint: add a label + tag, verify they come back, and normalize the key.
                            string metaBody = "{\"addLabels\":[\"WIP\"],\"setTags\":[{\"key\":\"Env\",\"value\":\"prod\"}]}";
                            using HttpRequestMessage metaReq = new HttpRequestMessage(HttpMethod.Put, baseUrl + "/v3.0/api/sessions/toolsess/metadata");
                            metaReq.Headers.Add("Authorization", "Bearer testkey123");
                            metaReq.Content = new StringContent(metaBody, System.Text.Encoding.UTF8, "application/json");
                            HttpResponseMessage metaRes = http.SendAsync(metaReq).GetAwaiter().GetResult();
                            string metaResBody = metaRes.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)metaRes.StatusCode, "SessionMetadataStatus");
                            MuxAssert.Contains("WIP", metaResBody, "label echoed");
                            MuxAssert.Contains("\"env\"", metaResBody, "tag key normalized to lowercase");
                            MuxAssert.Contains("prod", metaResBody, "tag value echoed");

                            // Metadata on an unknown session id is a 404.
                            using HttpRequestMessage metaMissing = new HttpRequestMessage(HttpMethod.Put, baseUrl + "/v3.0/api/sessions/no-such-session/metadata");
                            metaMissing.Headers.Add("Authorization", "Bearer testkey123");
                            metaMissing.Content = new StringContent("{\"addLabels\":[\"x\"]}", System.Text.Encoding.UTF8, "application/json");
                            HttpResponseMessage metaMissingRes = http.SendAsync(metaMissing).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(404, (int)metaMissingRes.StatusCode, "SessionMetadataMissingStatus");

                            // A tag whose key normalizes to empty is a 400.
                            using HttpRequestMessage metaBad = new HttpRequestMessage(HttpMethod.Put, baseUrl + "/v3.0/api/sessions/toolsess/metadata");
                            metaBad.Headers.Add("Authorization", "Bearer testkey123");
                            metaBad.Content = new StringContent("{\"setTags\":[{\"key\":\"!!!\",\"value\":\"x\"}]}", System.Text.Encoding.UTF8, "application/json");
                            HttpResponseMessage metaBadRes = http.SendAsync(metaBad).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(400, (int)metaBadRes.StatusCode, "SessionMetadataBadKeyStatus");

                            // A streamed chat with a non-existent working directory is rejected up front (400),
                            // before switching to SSE, so an editor client learns the path is bad cleanly.
                            string missingDir = Path.Combine(Path.GetTempPath(), "mux-missing-" + Guid.NewGuid().ToString("N"));
                            string wdBody = "{\"endpoint\":\"unit-ollama\",\"workingDirectory\":" + System.Text.Json.JsonSerializer.Serialize(missingDir) + ",\"messages\":[{\"role\":\"user\",\"content\":\"hi\"}]}";
                            using HttpRequestMessage wdReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/chat/stream");
                            wdReq.Headers.Add("Authorization", "Bearer testkey123");
                            wdReq.Content = new StringContent(wdBody, System.Text.Encoding.UTF8, "application/json");
                            HttpResponseMessage wdRes = http.SendAsync(wdReq).GetAwaiter().GetResult();
                            MuxAssert.AreEqual(400, (int)wdRes.StatusCode, "StreamMissingWorkingDirStatus");

                            // Checkpoints for a non-git directory report unavailable rather than erroring, and
                            // undo there restores nothing: the editor undo path degrades cleanly.
                            string plainDir = Path.Combine(Path.GetTempPath(), "mux-plain-" + Guid.NewGuid().ToString("N"));
                            Directory.CreateDirectory(plainDir);
                            try
                            {
                                using HttpRequestMessage cpReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/v3.0/api/checkpoints?workingDirectory=" + Uri.EscapeDataString(plainDir));
                                cpReq.Headers.Add("Authorization", "Bearer testkey123");
                                HttpResponseMessage cpRes = http.SendAsync(cpReq).GetAwaiter().GetResult();
                                string cpBody = cpRes.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                                MuxAssert.AreEqual(200, (int)cpRes.StatusCode, "CheckpointStatusStatus");
                                MuxAssert.Contains("\"isRepository\":false", cpBody, "non-repo reports not a repository");

                                using HttpRequestMessage undoReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/checkpoints/undo");
                                undoReq.Headers.Add("Authorization", "Bearer testkey123");
                                undoReq.Content = new StringContent("{\"workingDirectory\":" + System.Text.Json.JsonSerializer.Serialize(plainDir) + "}", System.Text.Encoding.UTF8, "application/json");
                                HttpResponseMessage undoRes = http.SendAsync(undoReq).GetAwaiter().GetResult();
                                string undoBody = undoRes.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                                MuxAssert.AreEqual(200, (int)undoRes.StatusCode, "CheckpointUndoStatus");
                                MuxAssert.Contains("\"restored\":false", undoBody, "nothing to undo in a non-repo");
                            }
                            finally
                            {
                                try { if (Directory.Exists(plainDir)) Directory.Delete(plainDir, true); } catch (Exception) { }
                            }
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }

                        return Task.CompletedTask;
                    }),
                    new TestCaseDescriptor("MuxServerRoutes", "OpenApiAndSwagger", "OpenAPI document and Swagger UI are complete and unauthenticated", (CancellationToken ct) =>
                    {
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));

                        // A key IS configured: the OpenAPI/Swagger routes must still be reachable without it.
                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>
                        {
                            new EndpointConfig { Name = "unit-ollama", AdapterType = AdapterTypeEnum.Ollama, BaseUrl = "http://127.0.0.1:11434", Model = "gemma3:4b", IsDefault = true }
                        };

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");
                        string baseUrl = "http://127.0.0.1:" + port;

                        try
                        {
                            using HttpClient http = new HttpClient();
                            http.Timeout = TimeSpan.FromSeconds(5);

                            // The OpenAPI document is served anonymously (no Authorization header), with a readiness retry.
                            string doc = string.Empty;
                            int docStatus = 0;
                            for (int attempt = 0; attempt < 20; attempt++)
                            {
                                try
                                {
                                    HttpResponseMessage r = http.GetAsync(baseUrl + "/openapi.json").GetAwaiter().GetResult();
                                    docStatus = (int)r.StatusCode;
                                    doc = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                                    break;
                                }
                                catch (Exception) { Thread.Sleep(100); }
                            }

                            MuxAssert.AreEqual(200, docStatus, "OpenApiStatus (unauthenticated)");

                            // It parses as JSON and is a well-formed OpenAPI 3 document.
                            using System.Text.Json.JsonDocument parsed = System.Text.Json.JsonDocument.Parse(doc);
                            System.Text.Json.JsonElement root = parsed.RootElement;
                            MuxAssert.AreEqual("3.0.3", root.GetProperty("openapi").GetString(), "OpenApiVersion");
                            MuxAssert.AreEqual("mux Local API", root.GetProperty("info").GetProperty("title").GetString(), "OpenApiTitle");
                            MuxAssert.AreEqual("9.9.9-test", root.GetProperty("info").GetProperty("version").GetString(), "OpenApiDocVersion");

                            // Paths are documented (a representative sample across registrars).
                            System.Text.Json.JsonElement paths = root.GetProperty("paths");
                            foreach (string p in new[] { "/v3.0/api/health", "/v3.0/api/endpoints", "/v3.0/api/chat", "/v3.0/api/sessions", "/v3.0/api/usage/summary", "/v3.0/api/runs", "/v3.0/api/prompt-catalog", "/v3.0/api/memories/{id}", "/v3.0/api/skill-packs/{id}/install", "/v3.0/api/usage/events/{id}" })
                            {
                                MuxAssert.IsTrue(paths.TryGetProperty(p, out _), "path documented: " + p);
                            }

                            // The chat operation carries a summary, a tag, and a request body referencing the ChatRequest schema.
                            System.Text.Json.JsonElement chatPost = paths.GetProperty("/v3.0/api/chat").GetProperty("post");
                            MuxAssert.IsTrue(chatPost.TryGetProperty("summary", out _), "chat has a summary");
                            MuxAssert.IsTrue(chatPost.TryGetProperty("requestBody", out _), "chat has a request body");
                            MuxAssert.Contains("ChatRequest", chatPost.GetProperty("requestBody").ToString(), "chat request body references ChatRequest");

                            // Component schemas and the bearer security scheme are present, and schemas carry examples.
                            System.Text.Json.JsonElement components = root.GetProperty("components");
                            System.Text.Json.JsonElement schemas = components.GetProperty("schemas");
                            foreach (string schema in new[] { "ChatRequest", "EndpointDto", "SessionSaveRequest", "ErrorResponse", "SettingsDto", "RunStateReply", "RunSummaryDto", "PromptCatalogEntryDto", "PromptOverrideDto" })
                            {
                                MuxAssert.IsTrue(schemas.TryGetProperty(schema, out _), "component schema present: " + schema);
                            }
                            MuxAssert.IsTrue(schemas.GetProperty("ChatRequest").TryGetProperty("example", out _), "ChatRequest carries an example object");
                            MuxAssert.IsTrue(components.GetProperty("securitySchemes").TryGetProperty("bearerAuth", out _), "bearer security scheme present");

                            // The Swagger UI is served (HTML) and is also anonymous.
                            HttpResponseMessage ui = http.GetAsync(baseUrl + "/swagger").GetAwaiter().GetResult();
                            string uiBody = ui.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            MuxAssert.AreEqual(200, (int)ui.StatusCode, "SwaggerStatus (unauthenticated)");
                            MuxAssert.Contains("swagger-ui", uiBody, "SwaggerBody");
                            MuxAssert.Contains("mux Local API", uiBody, "SwaggerTitle");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                        }

                        return Task.CompletedTask;
                    }),
                    new TestCaseDescriptor("MuxServerRoutes", "PromptCatalogRoutesAndProfileDto", "The prompt catalog lists/overrides/resets over HTTP and the profile DTO round-trips all three prompts", (CancellationToken ct) =>
                    {
                        string tempSessions = Path.Combine(Path.GetTempPath(), "mux-test-" + Guid.NewGuid().ToString("N"));
                        string tempConfig = Path.Combine(Path.GetTempPath(), "mux-cfg-" + Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tempConfig);
                        // Isolate config so the override/profile writes never touch the developer's real ~/.mux.
                        string? originalConfig = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
                        Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", tempConfig);

                        RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                        List<EndpointConfig> endpoints = new List<EndpointConfig>
                        {
                            new EndpointConfig { Name = "unit-ollama", AdapterType = AdapterTypeEnum.Ollama, BaseUrl = "http://127.0.0.1:11434", Model = "gemma3:4b", IsDefault = true }
                        };

                        MuxServer? server = null;
                        int port = 0;
                        for (int bindAttempt = 0; bindAttempt < 10 && server == null; bindAttempt++)
                        {
                            port = LocalServerFixture.FreeLoopbackPort();
                            rest.Port = port;
                            MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(tempSessions), () => endpoints, null);
                            try { candidate.Start(); server = candidate; }
                            catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                        }

                        MuxAssert.IsNotNull(server, "server bound to a loopback port");
                        string baseUrl = "http://127.0.0.1:" + port;

                        try
                        {
                            using HttpClient http = new HttpClient();
                            http.Timeout = TimeSpan.FromSeconds(5);
                            for (int attempt = 0; attempt < 20; attempt++)
                            {
                                try { http.GetAsync(baseUrl + "/v3.0/api/health").GetAwaiter().GetResult(); break; }
                                catch (Exception) { Thread.Sleep(100); }
                            }

                            // Catalog GET without a key -> 401.
                            HttpResponseMessage noKey = http.GetAsync(baseUrl + "/v3.0/api/prompt-catalog").GetAwaiter().GetResult();
                            MuxAssert.AreEqual(401, (int)noKey.StatusCode, "CatalogNoKeyStatus");

                            // Catalog GET with the key -> 200 and lists representative entries.
                            string listBody = GetAuthed(http, baseUrl + "/v3.0/api/prompt-catalog");
                            MuxAssert.Contains("tool.read_file", listBody, "catalog lists a tool description");
                            MuxAssert.Contains("compaction.user", listBody, "catalog lists the compaction framing");

                            // Set a valid override -> 200, reported overridden, effective reflects it.
                            string setResp = PutAuthed(http, baseUrl + "/v3.0/api/prompt-catalog/compaction.user", "{\"content\":\"Summarize the earlier turns below:\"}", out int setStatus);
                            MuxAssert.AreEqual(200, setStatus, "SetOverrideStatus");
                            MuxAssert.Contains("\"overridden\":true", setResp, "override in effect");
                            MuxAssert.Contains("Summarize the earlier turns below:", setResp, "effective reflects the override");

                            // GET reflects the override.
                            MuxAssert.Contains("Summarize the earlier turns below:", GetAuthed(http, baseUrl + "/v3.0/api/prompt-catalog"), "list reflects the override");

                            // DELETE resets -> 200, no longer overridden; a blank PUT is refused.
                            string resetResp = PutAuthed(http, baseUrl + "/v3.0/api/prompt-catalog/compaction.user", "", out int resetStatus, "DELETE");
                            MuxAssert.AreEqual(200, resetStatus, "ResetStatus");
                            MuxAssert.Contains("\"overridden\":false", resetResp, "override cleared");

                            // Dropping a required placeholder is rejected.
                            PutAuthed(http, baseUrl + "/v3.0/api/prompt-catalog/tool.run_process", "{\"content\":\"no tokens here\"}", out int badPlaceholder);
                            MuxAssert.AreEqual(400, badPlaceholder, "MissingPlaceholderRejected");

                            // A profile-scoped key has no operational override.
                            PutAuthed(http, baseUrl + "/v3.0/api/prompt-catalog/system", "{\"content\":\"x\"}", out int profileScoped);
                            MuxAssert.AreEqual(400, profileScoped, "ProfileScopeRejected");

                            // An unknown key is not found.
                            PutAuthed(http, baseUrl + "/v3.0/api/prompt-catalog/no.such.key", "{\"content\":\"x\"}", out int unknownKey);
                            MuxAssert.AreEqual(404, unknownKey, "UnknownKeyNotFound");

                            // Profile DTO gap fix: all three prompt fields round-trip through PUT and GET.
                            string profileBody = "{\"name\":\"Custom\",\"isActive\":true,\"systemPrompt\":\"S\",\"toolsDisabledPrompt\":\"TD\",\"compactionPrompt\":\"CP\"}";
                            string putProfileResp = PutAuthed(http, baseUrl + "/v3.0/api/prompts", profileBody, out int putProfileStatus, "POST");
                            MuxAssert.AreEqual(201, putProfileStatus, "PostProfileStatus");
                            MuxAssert.Contains("\"compactionPrompt\":\"CP\"", putProfileResp, "compaction prompt round-trips in the PUT response");
                            string getProfile = GetAuthed(http, baseUrl + "/v3.0/api/prompts");
                            MuxAssert.Contains("\"toolsDisabledPrompt\":\"TD\"", getProfile, "tools-disabled prompt exposed on GET");
                            MuxAssert.Contains("\"compactionPrompt\":\"CP\"", getProfile, "compaction prompt exposed on GET");
                        }
                        finally
                        {
                            server?.Stop();
                            server?.Dispose();
                            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", originalConfig);
                            try { if (Directory.Exists(tempSessions)) Directory.Delete(tempSessions, true); } catch (Exception) { }
                            try { if (Directory.Exists(tempConfig)) Directory.Delete(tempConfig, true); } catch (Exception) { }
                        }

                        return Task.CompletedTask;
                    })
                });
        }

        private static string GetAuthed(HttpClient http, string url)
        {
            using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("Authorization", "Bearer testkey123");
            HttpResponseMessage res = http.SendAsync(req).GetAwaiter().GetResult();
            return res.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }

        private static string PutAuthed(HttpClient http, string url, string body, out int status, string method = "PUT")
        {
            using HttpRequestMessage req = new HttpRequestMessage(new HttpMethod(method), url);
            req.Headers.Add("Authorization", "Bearer testkey123");
            req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            HttpResponseMessage res = http.SendAsync(req).GetAwaiter().GetResult();
            status = (int)res.StatusCode;
            return res.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }
    }
}
