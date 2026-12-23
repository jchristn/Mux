namespace Test.Shared.Suites.Routing
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.Sqlite;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Test.Shared.Support;

    /// <summary>
    /// Routing cases for the surfaces: event serialization, the usage database column and its migration, the REST
    /// routes, and a parity guard that every run builder passes routing.
    /// </summary>
    public static class RoutingSurfaceCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            addSync("StreamTerminalErrorKeepsSpendCap", "A chat stream stopped by a spend cap ends with spend_cap_reached, not a model backend failure", () =>
            {
                Mux.Server.Models.ErrorResponse capped = TerminalError(Mux.Server.Routes.ChatEventMapper.ToErrorEvent("Daily spend cap of $1.00 reached.", "spend_cap_reached"));
                MuxAssert.AreEqual("spend_cap_reached", capped.Code, "cap code kept");
                MuxAssert.AreEqual("Daily spend cap of $1.00 reached.", capped.Message, "cap message kept without the backend prefix");
                Mux.Server.Models.ErrorResponse failed = TerminalError(Mux.Server.Routes.ChatEventMapper.ToErrorEvent("connection refused", "model_error"));
                MuxAssert.IsTrue(failed.Message.StartsWith("The model backend failed: ", StringComparison.Ordinal), "other errors keep the backend wording");
                MuxAssert.AreNotEqual("spend_cap_reached", failed.Code, "other errors keep the upstream code");
            });

            addSync("EnvelopeRouteSelected", "route_selected serializes profile, rule, endpoint, model, call kind, and a warning", () =>
            {
                RouteSelectedEvent route = new RouteSelectedEvent { Profile = "frugal", Rule = "rule 2", EndpointName = "haiku", Model = "claude-haiku", CallKind = "main", Warning = "fell back" };
                using (JsonDocument doc = JsonDocument.Parse(AgentEventSerializer.ToEnvelopeLine(route)))
                {
                    JsonElement root = doc.RootElement;
                    MuxAssert.AreEqual("route_selected", root.GetProperty("eventType").GetString(), "type");
                    MuxAssert.AreEqual("frugal", root.GetProperty("profile").GetString(), "profile");
                    MuxAssert.AreEqual("rule 2", root.GetProperty("rule").GetString(), "rule");
                    MuxAssert.AreEqual("haiku", root.GetProperty("endpointName").GetString(), "endpoint");
                    MuxAssert.AreEqual("claude-haiku", root.GetProperty("model").GetString(), "model");
                    MuxAssert.AreEqual("main", root.GetProperty("callKind").GetString(), "call kind");
                    MuxAssert.AreEqual("fell back", root.GetProperty("warning").GetString(), "warning");
                }

                using (JsonDocument doc = JsonDocument.Parse(AgentEventSerializer.ToEnvelopeLine(new RouteSelectedEvent { Profile = "p", Rule = "default", EndpointName = "e", Model = "m" })))
                {
                    MuxAssert.IsFalse(doc.RootElement.TryGetProperty("warning", out JsonElement _), "no warning omitted");
                }
            });
            addSync("EnvelopeSpendStatus", "spend_status serializes run and daily spend, the caps, and an unpriced model", () =>
            {
                SpendStatusEvent spend = new SpendStatusEvent { RunUsd = 0.25, TodayUsd = 3.5, MaxRunUsd = 1, MaxDailyUsd = null, UnpricedModel = "mystery" };
                using (JsonDocument doc = JsonDocument.Parse(AgentEventSerializer.ToEnvelopeLine(spend)))
                {
                    JsonElement root = doc.RootElement;
                    MuxAssert.AreEqual("spend_status", root.GetProperty("eventType").GetString(), "type");
                    MuxAssert.AreEqual(0.25, root.GetProperty("runUsd").GetDouble(), "run");
                    MuxAssert.AreEqual(3.5, root.GetProperty("todayUsd").GetDouble(), "today");
                    MuxAssert.AreEqual(1.0, root.GetProperty("maxRunUsd").GetDouble(), "run cap");
                    MuxAssert.AreEqual(JsonValueKind.Null, root.GetProperty("maxDailyUsd").ValueKind, "daily cap off");
                    MuxAssert.AreEqual("mystery", root.GetProperty("unpricedModel").GetString(), "unpriced");
                }
            });
            addSync("EnvelopeSpendCapError", "The spend cap stop is an error event with code spend_cap_reached in the runtime category", () =>
            {
                using (JsonDocument doc = JsonDocument.Parse(AgentEventSerializer.ToEnvelopeLine(new ErrorEvent { Code = "spend_cap_reached", Message = "cap" })))
                {
                    MuxAssert.AreEqual("spend_cap_reached", doc.RootElement.GetProperty("code").GetString(), "code");
                    MuxAssert.AreEqual("runtime", doc.RootElement.GetProperty("failureCategory").GetString(), "category");
                }
            });
            add("UsageRecordsRoutingRule", "usage.db stores and returns the routing rule (schema 3)", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                string path = Path.Combine(dir, "usage.db");
                using (SqliteUsageStore store = new SqliteUsageStore(path, 30, 100000))
                {
                    UsageEvent routed = new UsageEvent { TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), EndpointName = "cheap", AdapterType = "OpenAiCompatible", Model = "cheap-model", RoutingRule = "explorers" };
                    UsageEvent plain = new UsageEvent { TimestampUnixMs = routed.TimestampUnixMs + 1, EndpointName = "own", AdapterType = "OpenAiCompatible", Model = "big-model" };
                    await store.InsertBatchAsync(new List<UsageEvent> { routed, plain }, ct).ConfigureAwait(false);
                    List<UsageEventRow> rows = await store.QueryEventsAsync(null, 1, 10, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("explorers", rows.Single(r => r.EndpointName == "cheap").RoutingRule, "rule stored");
                    MuxAssert.IsNull(rows.Single(r => r.EndpointName == "own").RoutingRule, "null when routing is off");
                }

                MuxAssert.AreEqual(3L, ReadSchemaVersion(path), "schema version 3");
            }));
            add("UsageSchemaMigratesAdditively", "A version 1 usage.db gains applied_effort and routing_rule and keeps its rows", (CancellationToken ct) => RoutingTestSupport.WithTempAsync(async (string dir) =>
            {
                string path = Path.Combine(dir, "usage.db");
                using (SqliteConnection old = new SqliteConnection("Data Source=" + path + ";Pooling=False"))
                {
                    old.Open();
                    using (SqliteCommand create = old.CreateCommand())
                    {
                        create.CommandText = "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version VALUES (1);" +
                            "CREATE TABLE usage_events (id INTEGER PRIMARY KEY AUTOINCREMENT, ts_utc INTEGER NOT NULL, run_id TEXT, session_id TEXT, job_id TEXT, call_kind TEXT NOT NULL, command TEXT, endpoint_name TEXT NOT NULL, adapter_type TEXT NOT NULL, model TEXT NOT NULL, base_host TEXT, project TEXT, iteration INTEGER, input_tokens INTEGER NOT NULL DEFAULT 0, cached_tokens INTEGER NOT NULL DEFAULT 0, output_tokens INTEGER NOT NULL DEFAULT 0, reasoning_tokens INTEGER NOT NULL DEFAULT 0, total_tokens INTEGER NOT NULL DEFAULT 0, ttft_ms INTEGER, stream_ms INTEGER, total_ms INTEGER, tokens_per_sec REAL, finish_reason TEXT, success INTEGER NOT NULL DEFAULT 1, error_code TEXT, retry_count INTEGER NOT NULL DEFAULT 0, pricing_ver TEXT);" +
                            "INSERT INTO usage_events (ts_utc, call_kind, endpoint_name, adapter_type, model) VALUES (" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ", 'primary', 'legacy', 'OpenAiCompatible', 'old-model');";
                        create.ExecuteNonQuery();
                    }
                }

                using (SqliteUsageStore store = new SqliteUsageStore(path, 30, 100000))
                {
                    List<UsageEventRow> rows = await store.QueryEventsAsync(null, 1, 10, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("legacy", rows.Single().EndpointName, "old row kept");
                    MuxAssert.IsNull(rows.Single().RoutingRule, "old row has no rule");
                    await store.InsertBatchAsync(new List<UsageEvent> { new UsageEvent { TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), EndpointName = "new", AdapterType = "OpenAiCompatible", Model = "m", RoutingRule = "r" } }, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(2L, await store.CountEventsAsync(null, ct).ConfigureAwait(false), "insert after migration");
                }

                MuxAssert.AreEqual(3L, ReadSchemaVersion(path), "bumped to 3");
                using (SqliteUsageStore again = new SqliteUsageStore(path, 30, 100000))
                {
                    MuxAssert.AreEqual(2L, await again.CountEventsAsync(null, ct).ConfigureAwait(false), "reopening is idempotent");
                }
            }));
            add("RestGetPutRoundTrip", "PUT /settings/routing saves routing.json and GET returns it with endpoints, caps, spend, and warnings", async (CancellationToken ct) =>
            {
                using EndpointTestHub hub = new EndpointTestHub();
                string empty = await hub.SendAsync(HttpMethod.Get, "/settings/routing", null, ct).ConfigureAwait(false);
                using (JsonDocument doc = JsonDocument.Parse(empty))
                {
                    MuxAssert.IsFalse(doc.RootElement.TryGetProperty("activeProfile", out JsonElement _), "off at first (null is omitted)");
                    MuxAssert.AreEqual(0, doc.RootElement.GetProperty("profiles").GetArrayLength(), "no profiles");
                    MuxAssert.AreEqual(4, doc.RootElement.GetProperty("callKinds").GetArrayLength(), "call kinds");
                    MuxAssert.AreEqual(0.0, doc.RootElement.GetProperty("spendTodayUsd").GetDouble(), "nothing spent");
                    MuxAssert.IsFalse(doc.RootElement.GetProperty("limits").TryGetProperty("maxRunUsd", out JsonElement _), "no run cap");
                }

                string body = "{\"activeProfile\":\"frugal\",\"profiles\":[{\"name\":\"frugal\",\"rules\":[{\"name\":\"cheap compaction\",\"when\":{\"callKind\":\"compaction\"},\"endpoint\":\"ghost\"},{\"endpoint\":\"sonnet\"},{\"endpoint\":\"after\"}]}]}";
                string saved = await hub.SendAsync(HttpMethod.Put, "/settings/routing", body, ct).ConfigureAwait(false);
                using (JsonDocument doc = JsonDocument.Parse(saved))
                {
                    MuxAssert.AreEqual("frugal", doc.RootElement.GetProperty("activeProfile").GetString(), "active");
                    JsonElement rules = doc.RootElement.GetProperty("profiles")[0].GetProperty("rules");
                    MuxAssert.AreEqual(3, rules.GetArrayLength(), "rules");
                    MuxAssert.AreEqual("compaction", rules[0].GetProperty("when").GetProperty("callKind").GetString(), "condition");
                    string warnings = doc.RootElement.GetProperty("warnings").ToString();
                    MuxAssert.Contains("ghost", warnings, "unknown endpoint warning");
                    MuxAssert.Contains("never reached", warnings, "unreachable rule warning");
                }

                RoutingConfig stored = new RoutingStore(hub.ConfigDirectory).Load();
                MuxAssert.AreEqual("frugal", stored.ActiveProfile, "written to routing.json");
                MuxAssert.AreEqual("cheap compaction", stored.Profiles[0].Rules[0].Name, "rule name on disk");
                await hub.SendAsync(HttpMethod.Put, "/settings/routing", "{\"activeProfile\":null,\"profiles\":[]}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(0, new RoutingStore(hub.ConfigDirectory).Load().Profiles.Count, "an empty list clears the profiles");
            });
            add("RestPutRejectsInvalid", "PUT /settings/routing answers 400 for invalid configurations and writes nothing", async (CancellationToken ct) =>
            {
                using EndpointTestHub hub = new EndpointTestHub();
                await hub.SendAsync(HttpMethod.Put, "/settings/routing", "{\"activeProfile\":\"a\",\"profiles\":[{\"name\":\"a\",\"rules\":[{\"endpoint\":\"x\"}]}]}", ct).ConfigureAwait(false);
                string[] bad =
                {
                    "{\"profiles\":null}",
                    "{}",
                    "{\"activeProfile\":\"nope\",\"profiles\":[]}",
                    "{\"profiles\":[{\"name\":\"a\",\"rules\":[{\"endpoint\":\"\"}]}]}",
                    "{\"profiles\":[{\"name\":\"a\",\"rules\":[{\"when\":{\"mode\":\"fast\"},\"endpoint\":\"x\"}]}]}",
                    "{\"profiles\":[{\"name\":\"a\",\"rules\":[{\"when\":{\"callKind\":\"chat\"},\"endpoint\":\"x\"}]}]}",
                    "{\"profiles\":[{\"name\":\"a\"},{\"name\":\"A\"}]}",
                    "not json"
                };
                foreach (string json in bad)
                {
                    using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Put, hub.ApiRoot + "/settings/routing") { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") })
                    using (HttpResponseMessage response = await hub.SendRawAsync(request, ct).ConfigureAwait(false))
                    {
                        MuxAssert.AreEqual(400, (int)response.StatusCode, "400 for " + json);
                    }
                }

                MuxAssert.AreEqual("a", new RoutingStore(hub.ConfigDirectory).Load().ActiveProfile, "unchanged");
            });
            addSync("EveryRunBuilderPassesRouting", "Every place that builds a run passes routing and limits (parity guard)", () =>
            {
                List<string> missing = new List<string>();
                int builders = 0;
                foreach (string file in Directory.EnumerateFiles(RepositoryRoot.Combine("src"), "*.cs", SearchOption.AllDirectories))
                {
                    string normalized = file.Replace('\\', '/');
                    if (normalized.Contains("/bin/", StringComparison.Ordinal) || normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/Test.", StringComparison.Ordinal)) continue;
                    string text = File.ReadAllText(file);
                    foreach (Match match in Regex.Matches(text, @"new AgentLoopOptions\([^)]*\)\s*\{(?<body>.*?)\n\s*\};", RegexOptions.Singleline))
                    {
                        builders++;
                        if (!match.Groups["body"].Value.Contains("Routing =", StringComparison.Ordinal)) missing.Add(Path.GetRelativePath(RepositoryRoot.Path, file));
                    }
                }

                MuxAssert.IsTrue(builders >= 7, "found the run builders (TUI, print, MCP, server, desktop, jobs, subagents): " + builders);
                MuxAssert.IsTrue(missing.Count == 0, "run builders without Routing: " + string.Join(", ", missing));
                string subagent = RepositoryRoot.ReadText("src/Mux.Core/Subagents/AgentLoopSubagentExecutor.cs");
                MuxAssert.Contains("SubagentName = definition.Name", subagent, "subagents carry their name for the subagent condition");
                string resolver = RepositoryRoot.ReadText("src/Mux.Cli/Commands/CommandRuntimeResolver.cs");
                MuxAssert.Contains("ResolveRouting(muxSettings, settings.Routing, configDirectory)", resolver, "CLI runs honor --routing");
                MuxAssert.Contains("RoutingCallKinds.Title", RepositoryRoot.ReadText("src/Mux.Server/Routes/ChatTurnPersister.cs"), "server titles routed");
                MuxAssert.Contains("RoutingCallKinds.Title", RepositoryRoot.ReadText("src/Mux.Desktop.Core/Conversation/AgentLoopTurnRunner.cs"), "desktop titles routed");
                MuxAssert.Contains("RoutingCallKinds.Summary", RepositoryRoot.ReadText("src/Mux.Server/Routes/ContextRoutes.cs"), "summaries routed");
            });
        }

        #endregion

        #region Private-Methods

        private static long ReadSchemaVersion(string path)
        {
            using (SqliteConnection connection = new SqliteConnection("Data Source=" + path + ";Pooling=False"))
            {
                connection.Open();
                using (SqliteCommand read = connection.CreateCommand())
                {
                    read.CommandText = "SELECT version FROM schema_version LIMIT 1;";
                    return Convert.ToInt64(read.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }

        private static Mux.Server.Models.ErrorResponse TerminalError(WatsonWebserver.Core.ServerSentEvent sse)
        {
            Mux.Server.Models.ErrorResponse? error = JsonSerializer.Deserialize<Mux.Server.Models.ErrorResponse>(sse.Data ?? string.Empty, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (error == null) throw new InvalidOperationException("The terminal error event carried no ErrorResponse.");
            return error;
        }

        #endregion
    }
}
