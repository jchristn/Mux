namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Net.Http;
    using System.Net.Sockets;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Server;
    using MuxCloud.Protocol;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for approval rules over REST: <c>GET</c> and <c>PUT /v3.0/api/settings/approval-rules</c>, and a
    /// live dashboard chat run where answering an approval with <c>always-pattern</c> saves a rule that then approves
    /// the next run without a prompt, the same for a caller relayed through Mux Cloud, and a relayed caller with remote
    /// approval off follows the same rules (calls they leave as ask are denied).
    /// </summary>
    public static class ApprovalRulesRestSuite
    {
        private const string SuiteId = "ApprovalRulesRest";
        private const string Key = "ruleskey123";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Approval rules over REST and in dashboard runs", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "GetPutRoundTrip", "PUT replaces the user's rules and GET returns them in order", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    string empty = await hub.SendAsync(HttpMethod.Get, "/settings/approval-rules", null, ct).ConfigureAwait(false);
                    using (JsonDocument doc = JsonDocument.Parse(empty))
                    {
                        MuxAssert.AreEqual(0, doc.RootElement.GetProperty("rules").GetArrayLength(), "no rules at first");
                        MuxAssert.IsTrue(doc.RootElement.TryGetProperty("projectRules", out JsonElement _), "projectRules present");
                        MuxAssert.IsTrue(doc.RootElement.TryGetProperty("warnings", out JsonElement _), "warnings present");
                    }

                    string body = "{\"rules\":[{\"tool\":\"run_process\",\"pattern\":\"dotnet test *\",\"action\":\"allow\",\"description\":\"tests\"},{\"tool\":\"run_process\",\"pattern\":\"rm -rf *\",\"action\":\"deny\",\"hard\":true},{\"tool\":\"github.*\",\"action\":\"ASK\"}]}";
                    string saved = await hub.SendAsync(HttpMethod.Put, "/settings/approval-rules", body, ct).ConfigureAwait(false);
                    using (JsonDocument doc = JsonDocument.Parse(saved))
                    {
                        JsonElement rules = doc.RootElement.GetProperty("rules");
                        MuxAssert.AreEqual(3, rules.GetArrayLength(), "three rules saved");
                        MuxAssert.AreEqual("allow", rules[0].GetProperty("action").GetString(), "action");
                        MuxAssert.AreEqual("tests", rules[0].GetProperty("description").GetString(), "description");
                        MuxAssert.IsTrue(rules[1].GetProperty("hard").GetBoolean(), "hard");
                        MuxAssert.AreEqual("ask", rules[2].GetProperty("action").GetString(), "action normalized to lowercase");
                        MuxAssert.AreEqual("user", rules[2].GetProperty("source").GetString(), "source");
                    }

                    List<ApprovalRule> stored = new ApprovalRuleStore(hub.ConfigDirectory).Load();
                    MuxAssert.AreEqual(3, stored.Count, "written to settings.json");
                    MuxAssert.AreEqual("dotnet test *", stored[0].Pattern, "pattern on disk");

                    string listed = await hub.SendAsync(HttpMethod.Get, "/settings/approval-rules", null, ct).ConfigureAwait(false);
                    using (JsonDocument doc = JsonDocument.Parse(listed)) MuxAssert.AreEqual("rm -rf *", doc.RootElement.GetProperty("rules")[1].GetProperty("pattern").GetString(), "GET returns the saved order");

                    await hub.SendAsync(HttpMethod.Put, "/settings/approval-rules", "{\"rules\":[]}", ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(0, new ApprovalRuleStore(hub.ConfigDirectory).Load().Count, "an empty list clears the rules");
                }),

                new TestCaseDescriptor(SuiteId, "PutRejectsInvalid", "PUT answers 400 for invalid rules and bodies and writes nothing", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    await hub.SendAsync(HttpMethod.Put, "/settings/approval-rules", "{\"rules\":[{\"tool\":\"a\",\"action\":\"ask\"}]}", ct).ConfigureAwait(false);
                    string[] bad =
                    {
                        "{\"rules\":[{\"tool\":\"a\",\"action\":\"maybe\"}]}",
                        "{\"rules\":[{\"tool\":\"a\",\"action\":\"allow\",\"hard\":true}]}",
                        "{\"rules\":[{\"tool\":\"a\",\"pattern\":\"x\\u0001\",\"action\":\"deny\"}]}",
                        "{\"rules\":[null]}",
                        "{}",
                        "not json"
                    };
                    foreach (string body in bad)
                    {
                        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Put, hub.ApiRoot + "/settings/approval-rules") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                        using HttpResponseMessage response = await hub.SendRawAsync(request, ct).ConfigureAwait(false);
                        string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, (int)response.StatusCode, body + " -> " + text);
                    }

                    MuxAssert.AreEqual(1, new ApprovalRuleStore(hub.ConfigDirectory).Load().Count, "the original rule is untouched");
                }),

                new TestCaseDescriptor(SuiteId, "GetShowsProjectRules", "GET with workingDirectory lists the project's rules, trust, and skipped allow rules", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    string root = Path.Combine(Path.GetTempPath(), "mux_rest_proj_" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        Directory.CreateDirectory(Path.Combine(root, ".git"));
                        Directory.CreateDirectory(Path.Combine(root, ".mux"));
                        File.WriteAllText(Path.Combine(root, ".mux", "settings.json"), "{ \"approvalRules\": [ { \"tool\": \"run_process\", \"pattern\": \"make *\", \"action\": \"allow\" }, { \"tool\": \"run_process\", \"pattern\": \"git push*\", \"action\": \"deny\" } ] }");
                        string body = await hub.SendAsync(HttpMethod.Get, "/settings/approval-rules?workingDirectory=" + Uri.EscapeDataString(root), null, ct).ConfigureAwait(false);
                        using JsonDocument doc = JsonDocument.Parse(body);
                        JsonElement project = doc.RootElement.GetProperty("projectRules");
                        MuxAssert.AreEqual(2, project.GetArrayLength(), "two project rules: " + body);
                        MuxAssert.AreEqual("project", project[0].GetProperty("source").GetString(), "source");
                        MuxAssert.IsFalse(project[0].GetProperty("applied").GetBoolean(), "untrusted allow is not applied");
                        MuxAssert.IsTrue(project[1].GetProperty("applied").GetBoolean(), "deny applies");
                        MuxAssert.IsFalse(doc.RootElement.GetProperty("projectTrusted").GetBoolean(), "not trusted");
                        MuxAssert.IsTrue(doc.RootElement.GetProperty("warnings").GetArrayLength() > 0, "skipped allow warned");
                        MuxAssert.Contains(".mux", doc.RootElement.GetProperty("projectFile").GetString(), "file path");

                        using HttpRequestMessage missing = new HttpRequestMessage(HttpMethod.Get, hub.ApiRoot + "/settings/approval-rules?workingDirectory=" + Uri.EscapeDataString(Path.Combine(root, "nope")));
                        using HttpResponseMessage response = await hub.SendRawAsync(missing, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(400, (int)response.StatusCode, "a missing directory is refused");
                    }
                    finally
                    {
                        if (Directory.Exists(root)) Directory.Delete(root, true);
                    }
                }),

                new TestCaseDescriptor(SuiteId, "OpenApiDocumentsRoutes", "The OpenAPI document lists both operations and their schemas", async (CancellationToken ct) =>
                {
                    using EndpointTestHub hub = new EndpointTestHub();
                    using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, hub.BaseUrl + "/openapi.json");
                    using HttpResponseMessage response = await hub.SendRawAsync(request, ct).ConfigureAwait(false);
                    string doc = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)response.StatusCode, "openapi served");
                    MuxAssert.Contains("getApprovalRules", doc, "GET documented");
                    MuxAssert.Contains("putApprovalRules", doc, "PUT documented");
                    MuxAssert.Contains("ApprovalRuleDto", doc, "schema documented");
                }),

                new TestCaseDescriptor(SuiteId, "ChatAlwaysPatternSavesRule", "Dashboard chat: always-pattern saves the suggested rule and the next run needs no prompt", async (CancellationToken ct) =>
                {
                    await RunSavedPatternAsync(false, ct).ConfigureAwait(false);
                }),

                new TestCaseDescriptor(SuiteId, "RelayedAlwaysPatternSavesRule", "A run relayed through Mux Cloud saves and uses rules exactly like a local one", async (CancellationToken ct) =>
                {
                    await RunSavedPatternAsync(true, ct).ConfigureAwait(false);
                }),

                new TestCaseDescriptor(SuiteId, "AskRulePromptNamesRule", "An ask rule's prompt carries matchedRule; a prompt no rule asked for carries none", async (CancellationToken ct) =>
                {
                    using ScriptedToolCallLlm llm = ScriptedToolCallLlm.Start();
                    await WithHubAsync(llm, async (MuxServer server, int port, string configDir, string workDir) =>
                    {
                        StreamResult plain = await StreamAsync(port, workDir, false, "y", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(1, plain.Approvals, "prompted by the policy");
                        MuxAssert.IsNull(plain.MatchedRule, "no rule asked");

                        await new ApprovalRuleStore(configDir).SaveAsync(new List<ApprovalRule?> { new ApprovalRule("run_process", "echo *", ApprovalRuleActionEnum.Ask) { Description = "check echoes" } }, ct).ConfigureAwait(false);
                        StreamResult asked = await StreamAsync(port, workDir, false, "y", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(1, asked.Approvals, "prompted");
                        MuxAssert.Contains("#1 ask run_process \"echo *\"", asked.MatchedRule, "the asking rule is named");
                    }).ConfigureAwait(false);
                }),

                new TestCaseDescriptor(SuiteId, "RemoteApprovalOffFollowsRules", "Relayed with remote approval off: an allow rule runs the tool, a call no rule allows is denied, a deny rule wins", async (CancellationToken ct) =>
                {
                    using ScriptedToolCallLlm llm = ScriptedToolCallLlm.Start();
                    await WithHubAsync(llm, async (MuxServer server, int port, string configDir, string workDir) =>
                    {
                        server.CloudPolicy.AllowRemoteToolApproval = false;
                        StreamResult unruled = await StreamAsync(port, workDir, true, null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(0, unruled.Approvals, "no prompt for a relayed caller");
                        MuxAssert.Contains("TOOL_OUTPUT_MISSING", unruled.Text, "a call left as ask is denied");

                        await new ApprovalRuleStore(configDir).SaveAsync(new List<ApprovalRule?> { new ApprovalRule("run_process", "echo *", ApprovalRuleActionEnum.Allow) }, ct).ConfigureAwait(false);
                        StreamResult allowed = await StreamAsync(port, workDir, true, null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(0, allowed.Approvals, "still no prompt");
                        MuxAssert.Contains("TOOL_OUTPUT_SEEN", allowed.Text, "the owner's allow rule applies to the relayed caller as to a local one");

                        await new ApprovalRuleStore(configDir).SaveAsync(new List<ApprovalRule?> { new ApprovalRule("run_process", "echo *", ApprovalRuleActionEnum.Allow), new ApprovalRule("run_process", "echo auto*", ApprovalRuleActionEnum.Deny) }, ct).ConfigureAwait(false);
                        StreamResult denied = await StreamAsync(port, workDir, false, null, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(0, denied.Approvals, "no prompt for a denied call");
                        MuxAssert.Contains("TOOL_OUTPUT_MISSING", denied.Text, "the later deny rule wins");
                    }).ConfigureAwait(false);
                })
            });
        }

        private static async Task RunSavedPatternAsync(bool relayed, CancellationToken ct)
        {
            using ScriptedToolCallLlm llm = ScriptedToolCallLlm.Start();
            await WithHubAsync(llm, async (MuxServer server, int port, string configDir, string workDir) =>
            {
                StreamResult first = await StreamAsync(port, workDir, relayed, "always-pattern", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(1, first.Approvals, "prompted once");
                MuxAssert.AreEqual("echo auto-tool-ran|echo auto-tool-ran *", first.SuggestedPattern, "suggested pattern in the approval_requested frame");
                MuxAssert.AreEqual("always-pattern", first.RecordedDecision, "the decision is recorded as sent");
                MuxAssert.Contains("TOOL_OUTPUT_SEEN", first.Text, "approved");

                List<ApprovalRule> rules = new ApprovalRuleStore(configDir).Load();
                MuxAssert.AreEqual(1, rules.Count, "rule saved to settings.json");
                MuxAssert.AreEqual("echo auto-tool-ran|echo auto-tool-ran *", rules[0].Pattern, "the suggested pattern was saved");

                StreamResult second = await StreamAsync(port, workDir, relayed, null, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(0, second.Approvals, "no prompt the second time");
                MuxAssert.Contains("TOOL_OUTPUT_SEEN", second.Text, "the saved rule approved the call");
            }).ConfigureAwait(false);
        }

        private static async Task<StreamResult> StreamAsync(int port, string workDir, bool relayed, string? decision, CancellationToken ct)
        {
            using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            http.DefaultRequestHeaders.Add("Authorization", "Bearer " + Key);
            string payload = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["Endpoint"] = "scripted",
                ["WorkingDirectory"] = workDir,
                ["Messages"] = new object[] { new Dictionary<string, object?> { ["Role"] = "user", ["Content"] = "Run the tool." } }
            });
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:" + port + "/v3.0/api/chat/stream") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
            if (relayed) request.Headers.Add(TunnelProtocol.RelayHeader, TunnelProtocol.RelayHeaderValue);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)response.StatusCode, "stream status");

            StreamResult result = new StreamResult();
            StringBuilder text = new StringBuilder();
            using Stream stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
            string currentEvent = string.Empty;
            while (true)
            {
                string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line == null) break;
                if (line.StartsWith("event:", StringComparison.Ordinal))
                {
                    currentEvent = line.Substring(6).Trim();
                    continue;
                }

                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                string data = line.Substring(5).Trim();
                if (currentEvent == "assistant_text")
                {
                    using JsonDocument delta = JsonDocument.Parse(data);
                    text.Append(delta.RootElement.GetProperty("text").GetString());
                }
                else if (currentEvent == "approval_requested")
                {
                    result.Approvals++;
                    using JsonDocument prompt = JsonDocument.Parse(data);
                    if (prompt.RootElement.TryGetProperty("suggestedPattern", out JsonElement suggested) && suggested.ValueKind == JsonValueKind.String) result.SuggestedPattern = suggested.GetString();
                    if (prompt.RootElement.TryGetProperty("matchedRule", out JsonElement rule) && rule.ValueKind == JsonValueKind.String) result.MatchedRule = rule.GetString();
                    string path = "/v3.0/api/runs/" + Uri.EscapeDataString(prompt.RootElement.GetProperty("runId").GetString() ?? string.Empty) + "/approvals/" + Uri.EscapeDataString(prompt.RootElement.GetProperty("toolCallId").GetString() ?? string.Empty);
                    using HttpRequestMessage approve = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:" + port + path) { Content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, string> { ["decision"] = decision ?? "n" }), Encoding.UTF8, "application/json") };
                    if (relayed) approve.Headers.Add(TunnelProtocol.RelayHeader, TunnelProtocol.RelayHeaderValue);
                    using HttpResponseMessage approved = await http.SendAsync(approve, ct).ConfigureAwait(false);
                    string reply = await approved.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)approved.StatusCode, "decision accepted: " + reply);
                    using JsonDocument replyDoc = JsonDocument.Parse(reply);
                    result.RecordedDecision = replyDoc.RootElement.GetProperty("decision").GetString();
                }
                else if (currentEvent == "turn_completed" || currentEvent == "error")
                {
                    text.Append(' ').Append(data);
                }
            }

            result.Text = text.ToString();
            return result;
        }

        private static async Task WithHubAsync(ScriptedToolCallLlm llm, Func<MuxServer, int, string, string, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-rules-hub-" + Guid.NewGuid().ToString("N"));
            string workDir = Path.Combine(dir, "work");
            Directory.CreateDirectory(workDir);
            string? original = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", dir);
            List<EndpointConfig> endpoints = new List<EndpointConfig>
            {
                new EndpointConfig { Name = "scripted", AdapterType = AdapterTypeEnum.OpenAiCompatible, BaseUrl = llm.BaseUrl, Model = "scripted", IsDefault = true }
            };
            RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = Key };
            MuxServer? server = null;
            int port = 0;
            try
            {
                for (int attempt = 0; attempt < 10 && server == null; attempt++)
                {
                    port = FreePort();
                    rest.Port = port;
                    MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(Path.Combine(dir, "sessions")), () => endpoints, null, null, null, true);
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

                MuxAssert.IsNotNull(server, "hub bound");
                await body(server!, port, dir, workDir).ConfigureAwait(false);
            }
            finally
            {
                if (server != null)
                {
                    server.Stop();
                    server.Dispose();
                }

                Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", original);
                try
                {
                    Directory.Delete(dir, true);
                }
                catch (Exception)
                {
                }
            }
        }

        private static int FreePort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private sealed class StreamResult
        {
            public int Approvals { get; set; }

            public string Text { get; set; } = string.Empty;

            public string? SuggestedPattern { get; set; }

            public string? RecordedDecision { get; set; }

            public string? MatchedRule { get; set; }
        }
    }
}
