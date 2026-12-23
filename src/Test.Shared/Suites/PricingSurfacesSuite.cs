namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Net.WebSockets;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Commands;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Pricing;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;
    using Mux.Localization;
    using Mux.Server.Runs;
    using Test.Shared.Support;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// Touchstone suite for the pricing source on every user surface: <c>mux pricing</c> (text and
    /// <c>--output-format json</c>, through the real program entry), its argument parser, the terminal's <c>/pricing</c>,
    /// the REST routes (<c>/v3.0/api/pricing/source</c>, <c>/refresh</c>, <c>/providers</c>, and origins on
    /// <c>/pricing/models</c>), the <c>pricing_refreshed</c> WebSocket frame, the desktop status line, and the settings
    /// catalog. Remote calls go to a fake Weathertop on 127.0.0.1.
    /// </summary>
    public static class PricingSurfacesSuite
    {
        #region Private-Members

        private const string SuiteId = "PricingSurfaces";
        private const string Key = "pricing-test-key";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the pricing surfaces suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the pricing surface cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>();
            void Add(string id, string name, Func<CancellationToken, Task> body)
            {
                cases.Add(new TestCaseDescriptor(SuiteId, id, name, body));
            }

            // --- CLI ---
            Add("ArgumentsParse", "mux pricing arguments parse actions, operands, options, and reject unknown ones", (CancellationToken ct) =>
            {
                PricingArguments none = PricingArguments.Parse(Array.Empty<string>());
                MuxAssert.AreEqual("status", none.Action, "default action");
                PricingArguments source = PricingArguments.Parse(new[] { "Source", "weathertop", "--no-refresh", "--output-format", "json", "--config-dir", "/tmp/x" });
                MuxAssert.AreEqual("source", source.Action, "lowercased action");
                MuxAssert.AreEqual("weathertop", source.Target, "target");
                MuxAssert.IsTrue(source.NoRefresh && source.Json, "flags");
                MuxAssert.IsNull(source.Error, "config dir skipped");
                PricingArguments show = PricingArguments.Parse(new[] { "show", "--model", "gpt-5.5", "--adapter", "vertex" });
                MuxAssert.AreEqual("gpt-5.5", show.Target, "show takes --model");
                MuxAssert.AreEqual(AdapterTypeEnum.Vertex, show.Adapter ?? AdapterTypeEnum.Ollama, "adapter");
                PricingArguments estimate = PricingArguments.Parse(new[] { "estimate", "--provider", "openai", "--model", "gpt-5.5", "--input", "1000", "--cached", "10", "--cache-write", "5", "--output", "200", "--date", "2026-12-01" });
                MuxAssert.AreEqual(1000L, estimate.InputTokens, "input");
                MuxAssert.AreEqual(10L, estimate.CachedTokens, "cached");
                MuxAssert.AreEqual(5L, estimate.CacheWriteTokens, "cache write");
                MuxAssert.AreEqual(200L, estimate.OutputTokens, "output");
                MuxAssert.AreEqual(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), estimate.Date ?? DateTime.MinValue, "date in UTC");
                foreach (string[] bad in new[] { new[] { "--bogus" }, new[] { "show", "--adapter", "nope" }, new[] { "estimate", "--input", "-5" }, new[] { "--output-format", "xml" }, new[] { "source", "a", "b" }, new[] { "estimate", "--date", "someday" } })
                {
                    MuxAssert.IsNotNull(PricingArguments.Parse(bad).Error, "rejects " + String.Join(" ", bad));
                }

                return Task.CompletedTask;
            });
            Add("CliStatusTextAndJson", "mux pricing shows the source in text and in JSON with the contract version", (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["mine"] = new ModelPricing(1, 1, 1) });
                CliInvocationResult text = Cli(context, "pricing");
                MuxAssert.AreEqual(0, text.ExitCode, "exit 0: " + text.StdErr);
                MuxAssert.Contains("Pricing source: file (pricing.json)", text.StdOut, "text names the source");
                CliInvocationResult json = Cli(context, "pricing", "status", "--output-format", "json");
                using JsonDocument doc = JsonDocument.Parse(json.StdOut.Trim());
                MuxAssert.AreEqual("file", doc.RootElement.GetProperty("source").GetString(), "json source");
                MuxAssert.AreEqual(1, doc.RootElement.GetProperty("modelCount").GetInt32(), "json count");
                MuxAssert.IsTrue(doc.RootElement.TryGetProperty("contractVersion", out JsonElement _), "contract version");
                return Task.CompletedTask;
            });
            Add("CliSourceSwitchAndRefresh", "mux pricing source switches and refreshes; refresh reports success and failure with exit codes", (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.WriteSettings((PricingSettings p) => { p.Weathertop.BaseUrl = fake.Url; p.Weathertop.Providers = new List<string> { "anthropic" }; p.AutoRefresh = false; });
                CliInvocationResult switched = Cli(context, "pricing", "source", "weathertop", "--output-format", "json");
                MuxAssert.AreEqual(0, switched.ExitCode, "switched: " + switched.StdOut + switched.StdErr);
                using (JsonDocument doc = JsonDocument.Parse(switched.StdOut.Trim()))
                {
                    MuxAssert.IsTrue(doc.RootElement.GetProperty("success").GetBoolean(), "success");
                    MuxAssert.AreEqual(4, doc.RootElement.GetProperty("refresh").GetProperty("modelCount").GetInt32(), "refreshed");
                    MuxAssert.AreEqual("weathertop", doc.RootElement.GetProperty("status").GetProperty("source").GetString(), "status");
                }

                MuxAssert.AreEqual("weathertop", context.Service.LoadSettings().Source, "saved");
                CliInvocationResult ok = Cli(context, "pricing", "refresh");
                MuxAssert.AreEqual(0, ok.ExitCode, "refresh ok");
                MuxAssert.Contains("Refreshed weathertop: 4 model prices cached.", ok.StdOut, "text result");
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Problem(503, "not_ready", "warming"));
                CliInvocationResult failed = Cli(context, "pricing", "refresh", "--output-format", "json");
                MuxAssert.AreEqual(1, failed.ExitCode, "refresh failure exits 1");
                using (JsonDocument doc = JsonDocument.Parse(failed.StdOut.Trim()))
                {
                    MuxAssert.AreEqual("not_ready", doc.RootElement.GetProperty("errorCode").GetString(), "error code");
                }

                CliInvocationResult unknown = Cli(context, "pricing", "source", "nope");
                MuxAssert.AreEqual(2, unknown.ExitCode, "unknown source exits 2");
                MuxAssert.Contains("Known sources: file, weathertop", unknown.StdErr, "lists sources");
                CliInvocationResult quiet = Cli(context, "pricing", "source", "file", "--no-refresh");
                MuxAssert.AreEqual(0, quiet.ExitCode, "back to file");
                MuxAssert.AreEqual("file", context.Service.LoadSettings().Source, "file saved");
                return Task.CompletedTask;
            });
            Add("CliShowAndProviders", "mux pricing show explains a model's price and origin; providers lists sources with the active one", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop(fake.Url, new[] { "anthropic", "google-vertex" });
                await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                CliInvocationResult show = Cli(context, "pricing", "show", "claude-opus-5-5-20261201", "--adapter", "vertex", "--output-format", "json");
                MuxAssert.AreEqual(0, show.ExitCode, "exit 0");
                using (JsonDocument doc = JsonDocument.Parse(show.StdOut.Trim()))
                {
                    JsonElement model = doc.RootElement.GetProperty("model");
                    MuxAssert.AreEqual("claude-opus-5-5", model.GetProperty("matchedModel").GetString(), "matched");
                    MuxAssert.AreEqual("provider", model.GetProperty("origin").GetString(), "origin");
                    MuxAssert.AreEqual("google-vertex", model.GetProperty("upstream").GetString(), "adapter picked vertex");
                }

                CliInvocationResult text = Cli(context, "pricing", "show", "claude-opus-5-5");
                MuxAssert.Contains("claude-opus-5-5: input $4.00, cached $0.20, output $20.00 per million tokens (provider)", text.StdOut, "text line");
                MuxAssert.AreEqual(1, Cli(context, "pricing", "show", "ghost-model").ExitCode, "unpriced exits 1");
                CliInvocationResult all = Cli(context, "pricing", "show", "--output-format", "json");
                using (JsonDocument doc = JsonDocument.Parse(all.StdOut.Trim()))
                {
                    MuxAssert.IsTrue(doc.RootElement.GetProperty("count").GetInt32() >= 4, "every price");
                }

                CliInvocationResult providers = Cli(context, "pricing", "providers");
                MuxAssert.Contains("* weathertop:", providers.StdOut, "active marked");
                MuxAssert.Contains("  file:", providers.StdOut, "file listed");
                MuxAssert.AreEqual(2, Cli(context, "pricing", "frobnicate").ExitCode, "unknown action exits 2");
            });
            Add("CliEstimate", "mux pricing estimate prices usage through the provider and needs provider and model", (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop(fake.Url);
                fake.Set("POST /v1/estimates", FakeWeathertopReply.Json("{\"items\":[{\"id\":\"1\",\"matched_model\":\"gpt-5.5\",\"total\":\"0.0105\",\"unpriced\":[],\"warnings\":[]}],\"total\":\"0.0105\",\"errors\":0}"));
                CliInvocationResult text = Cli(context, "pricing", "estimate", "--provider", "openai", "--model", "gpt-5.5", "--input", "1000", "--output", "200");
                MuxAssert.AreEqual(0, text.ExitCode, "exit 0: " + text.StdErr);
                MuxAssert.Contains("Total: $0.0105 (priced as gpt-5.5)", text.StdOut, "total");
                MuxAssert.AreEqual(2, Cli(context, "pricing", "estimate", "--model", "gpt-5.5").ExitCode, "provider required");
                context.WriteSettings((PricingSettings p) => p.Source = "file");
                CliInvocationResult refused = Cli(context, "pricing", "estimate", "--provider", "openai", "--model", "gpt-5.5", "--output-format", "json");
                MuxAssert.AreEqual(1, refused.ExitCode, "file cannot estimate");
                MuxAssert.Contains("weathertop", refused.StdOut, "json error names a capable source");
                return Task.CompletedTask;
            });

            // --- terminal ---
            Add("TerminalPricingCommand", "/pricing shows the source, lists providers, switches, refreshes, and explains a model in the terminal", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext();
                context.WriteSettings((PricingSettings p) => { p.Weathertop.BaseUrl = fake.Url; p.Weathertop.Providers = new List<string> { "anthropic" }; p.AutoRefresh = false; });
                HeadlessBackend backend = new HeadlessBackend(200, 50);
                await using (JobManager jobs = new JobManager(EchoRunner, maxConcurrency: 1))
                using (MuxTuiApp app = new MuxTuiApp(backend, jobs, "demo", ApprovalPolicyEnum.AutoApprove, workingDirectory: context.Directory))
                {
                    await SubmitAndWaitAsync(backend, app, "/pricing", "Pricing source: file", ct).ConfigureAwait(false);
                    await SubmitAndWaitAsync(backend, app, "/pricing providers", "weathertop:", ct).ConfigureAwait(false);
                    await SubmitAndWaitAsync(backend, app, "/pricing source nope", "Unknown pricing source 'nope'", ct).ConfigureAwait(false);
                    await SubmitAndWaitAsync(backend, app, "/pricing source weathertop", "Refreshed weathertop: 4 model prices cached.", ct).ConfigureAwait(false);
                    await SubmitAndWaitAsync(backend, app, "/pricing show claude-opus-5-5", "Provider: anthropic", ct).ConfigureAwait(false);
                    await SubmitAndWaitAsync(backend, app, "/pricing frob", "Usage: /pricing", ct).ConfigureAwait(false);
                    fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Problem(500, "internal_error", "boom"));
                    await SubmitAndWaitAsync(backend, app, "/pricing refresh", "Refresh failed (internal_error)", ct).ConfigureAwait(false);
                }

                MuxAssert.AreEqual("weathertop", context.Service.LoadSettings().Source, "switched from the terminal");
            });

            // --- REST and WebSocket ---
            Add("RestSourceRoutes", "GET and PUT /pricing/source, POST /pricing/refresh, and GET /pricing/providers work end to end", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using LocalServerFixture server = LocalServerFixture.Start(Key);
                WriteWeathertopSettings(server.ConfigDirectory, fake.Url);
                JsonElement status = await JsonAsync(server, HttpMethod.Get, "/v3.0/api/pricing/source", null, 200, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("file", status.GetProperty("source").GetString(), "starts on file");
                await JsonAsync(server, HttpMethod.Put, "/v3.0/api/pricing/source", "{\"source\":\"nope\"}", 400, ct).ConfigureAwait(false);
                await JsonAsync(server, HttpMethod.Put, "/v3.0/api/pricing/source", "{\"source\":\"\"}", 400, ct).ConfigureAwait(false);
                JsonElement switched = await JsonAsync(server, HttpMethod.Put, "/v3.0/api/pricing/source", "{\"source\":\"weathertop\",\"refresh\":true}", 200, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("weathertop", switched.GetProperty("source").GetString(), "switched");
                MuxAssert.AreEqual(4, switched.GetProperty("providerModelCount").GetInt32(), "refreshed on switch");
                MuxAssert.IsFalse(switched.GetProperty("stale").GetBoolean(), "fresh");
                JsonElement refreshed = await JsonAsync(server, HttpMethod.Post, "/v3.0/api/pricing/refresh", null, 200, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(refreshed.GetProperty("success").GetBoolean(), "refresh ok");
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Problem(503, "not_ready", "warming"));
                JsonElement failed = await JsonAsync(server, HttpMethod.Post, "/v3.0/api/pricing/refresh", null, 200, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(failed.GetProperty("success").GetBoolean(), "failure is a 200 with success false");
                MuxAssert.AreEqual("not_ready", failed.GetProperty("errorCode").GetString(), "code");
                JsonElement providers = await JsonAsync(server, HttpMethod.Get, "/v3.0/api/pricing/providers?sortBy=name", null, 200, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(2, providers.GetProperty("totalCount").GetInt32(), "two providers");
                MuxAssert.IsTrue(providers.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "weathertop").GetProperty("active").GetBoolean(), "weathertop active");
                await JsonAsync(server, HttpMethod.Get, "/v3.0/api/pricing/source", null, 401, ct, bearer: null).ConfigureAwait(false);
            });
            Add("RestModelsCarryOrigin", "GET /pricing/models lists effective prices with origin and upstream; DELETE removes only pricing.json entries", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using LocalServerFixture server = LocalServerFixture.Start(Key);
                WriteWeathertopSettings(server.ConfigDirectory, fake.Url);
                new PricingStore(server.ConfigDirectory).Save(new PricingTable { Models = { ["claude-opus-5-5"] = new ModelPricing(1, 0.1, 2) } });
                await JsonAsync(server, HttpMethod.Put, "/v3.0/api/pricing/source", "{\"source\":\"weathertop\"}", 200, ct).ConfigureAwait(false);
                JsonElement opus = await JsonAsync(server, HttpMethod.Get, "/v3.0/api/pricing/models/claude-opus-5-5", null, 200, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("override", opus.GetProperty("origin").GetString(), "override origin");
                MuxAssert.AreEqual(1.0, opus.GetProperty("inputPerMTok").GetDouble(), "override price");
                JsonElement sonnet = await JsonAsync(server, HttpMethod.Get, "/v3.0/api/pricing/models/claude-sonnet-4-6", null, 200, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("provider", sonnet.GetProperty("origin").GetString(), "provider origin");
                MuxAssert.AreEqual("anthropic", sonnet.GetProperty("upstream").GetString(), "upstream");
                JsonElement page = await JsonAsync(server, HttpMethod.Get, "/v3.0/api/pricing/models?pageSize=100", null, 200, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(page.GetProperty("totalCount").GetInt32() >= 4, "effective list");
                await JsonAsync(server, HttpMethod.Delete, "/v3.0/api/pricing/models/claude-sonnet-4-6", null, 404, ct).ConfigureAwait(false);
                JsonElement removed = await JsonAsync(server, HttpMethod.Delete, "/v3.0/api/pricing/models/claude-opus-5-5", null, 200, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("override", removed.GetProperty("origin").GetString(), "removed override");
                JsonElement after = await JsonAsync(server, HttpMethod.Get, "/v3.0/api/pricing/models/claude-opus-5-5", null, 200, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4.0, after.GetProperty("inputPerMTok").GetDouble(), "falls back to the provider price");
            });
            Add("WebSocketPricingRefreshed", "A refresh through REST sends pricing_refreshed to subscribed WebSocket clients, without prices", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using LocalServerFixture server = LocalServerFixture.Start(Key);
                WriteWeathertopSettings(server.ConfigDirectory, fake.Url);
                new SettingsStore(server.ConfigDirectory).Save(WithSource(server.ConfigDirectory, "weathertop"));
                using ClientWebSocket ws = new ClientWebSocket();
                await TestWebSockets.Bearer(ws, Key).ConnectAsync(new Uri("ws://127.0.0.1:" + server.Port + "/v3.0/ws"), ct).ConfigureAwait(false);
                await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                await ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("{\"action\":\"subscribe\",\"all\":true}")), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
                await Task.Delay(300, ct).ConfigureAwait(false);
                await JsonAsync(server, HttpMethod.Post, "/v3.0/api/pricing/refresh", null, 200, ct).ConfigureAwait(false);
                string frame = await ReceiveUntilAsync(ws, ConfigEventFrames.PricingRefreshedEvent, ct).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(frame);
                MuxAssert.AreEqual("weathertop", doc.RootElement.GetProperty("source").GetString(), "source");
                MuxAssert.IsTrue(doc.RootElement.GetProperty("success").GetBoolean(), "success");
                MuxAssert.AreEqual(4, doc.RootElement.GetProperty("modelCount").GetInt32(), "count");
                MuxAssert.DoesNotContain("inputPerMTok", frame, "no prices in the frame");
            });
            Add("FrameShape", "The pricing_refreshed frame carries source, success, modelCount, fetchedUtc, and errorCode", (CancellationToken ct) =>
            {
                PricingRefreshResult result = new PricingRefreshResult { Source = "weathertop", Success = false, ErrorCode = "network", ModelCount = 0 };
                using JsonDocument doc = JsonDocument.Parse(ConfigEventFrames.PricingRefreshed(result));
                MuxAssert.AreEqual("pricing_refreshed", doc.RootElement.GetProperty("eventType").GetString(), "event type");
                MuxAssert.AreEqual("network", doc.RootElement.GetProperty("errorCode").GetString(), "error code");
                MuxAssert.AreEqual(JsonValueKind.Null, doc.RootElement.GetProperty("fetchedUtc").ValueKind, "no fetch time");
                MuxAssert.Throws<ArgumentNullException>(() => ConfigEventFrames.PricingRefreshed(null!), "null refused");
                return Task.CompletedTask;
            });

            // --- desktop and settings ---
            Add("DesktopStatusLine", "The desktop status line describes file, never-fetched, fetched, and failed provider states", async (CancellationToken ct) =>
            {
                ILocalizationService? previous = Localizer.Current;
                LocalizationService localization = new LocalizationService();
                localization.SetActiveLocale("en");
                Localizer.Current = localization;
                try
                {
                    await DesktopStatusCoreAsync(ct).ConfigureAwait(false);
                    foreach (LocaleInfo locale in localization.SupportedLocales)
                    {
                        localization.SetActiveLocale(locale.Code);
                        string line = String.Format(System.Globalization.CultureInfo.InvariantCulture, localization.Get("pricing.status.provider"), "Weathertop", 4, "today", 1);
                        MuxAssert.IsTrue(line.Contains("Weathertop", StringComparison.Ordinal) && line.Contains('4'), locale.Code + " status format renders: " + line);
                    }
                }
                finally
                {
                    Localizer.Current = previous;
                }
            });
            Add("SettingsCatalogListsPricing", "The settings catalog exposes every pricing setting with its choices", (CancellationToken ct) =>
            {
                List<string> paths = Mux.Server.Administration.SettingsCatalog.All.Select(f => f.Path).ToList();
                foreach (string path in new[] { "pricing.source", "pricing.refreshHours", "pricing.overridesWin", "pricing.autoRefresh", "pricing.weathertop.baseUrl", "pricing.weathertop.providers", "pricing.weathertop.timeoutSeconds", "pricing.weathertop.maxRetryAfterSeconds" })
                {
                    MuxAssert.IsTrue(paths.Contains(path), path + " listed");
                }

                return Task.CompletedTask;
            });

            return new TestSuiteDescriptor(SuiteId, "Pricing source on the CLI, terminal, REST, WebSocket, and desktop", cases);
        }

        #endregion

        #region Private-Methods

        private static async Task DesktopStatusCoreAsync(CancellationToken ct)
        {
            using PricingTestContext context = new PricingTestContext(activate: false);
            context.WritePricingFile(new Dictionary<string, ModelPricing> { ["mine"] = new ModelPricing(1, 1, 1) });
            MuxAssert.Contains("pricing.json (1", DesktopPricingStatus.Describe(context.Service), "file");
            using FakeWeathertopServer fake = new FakeWeathertopServer();
            context.UseWeathertop(fake.Url, new[] { "anthropic" });
            MuxAssert.Contains("not fetched yet", DesktopPricingStatus.Describe(context.Service), "never fetched");
            await context.Service.RefreshAsync(ct).ConfigureAwait(false);
            MuxAssert.Contains("Weathertop: 4 model prices", DesktopPricingStatus.Describe(context.Service), "fetched");
            fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Problem(500, "internal_error", "boom"));
            await context.Service.RefreshAsync(ct).ConfigureAwait(false);
            MuxAssert.Contains("Last refresh failed", DesktopPricingStatus.Describe(context.Service), "failure shown");
            MuxAssert.IsNotNull(DesktopPricingStatus.TryBuild(context.Service), "effective table");
        }

        private static CliInvocationResult Cli(PricingTestContext context, params string[] args)
        {
            TextWriter originalOut = Console.Out;
            TextWriter originalErr = Console.Error;
            StringWriter stdout = new StringWriter();
            StringWriter stderr = new StringWriter();
            try
            {
                Console.SetOut(stdout);
                Console.SetError(stderr);
                int exitCode = Mux.Cli.Program.Main(args.Concat(new[] { "--config-dir", context.Directory }).ToArray());
                return new CliInvocationResult(exitCode, stdout.ToString(), stderr.ToString());
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalErr);
            }
        }

        private static void WriteWeathertopSettings(string directory, string url)
        {
            SettingsStore store = new SettingsStore(directory);
            MuxSettings settings = store.LoadPersisted();
            settings.Pricing.AutoRefresh = false;
            settings.Pricing.Weathertop.BaseUrl = url;
            settings.Pricing.Weathertop.Providers = new List<string> { "anthropic" };
            store.Save(settings);
        }

        private static MuxSettings WithSource(string directory, string source)
        {
            MuxSettings settings = new SettingsStore(directory).LoadPersisted();
            settings.Pricing.Source = source;
            return settings;
        }

        private static async Task<JsonElement> JsonAsync(LocalServerFixture server, HttpMethod method, string path, string? body, int expected, CancellationToken ct, string? bearer = Key)
        {
            using HttpResponseMessage response = await server.SendAsync(method, path, bearer, body, null, ct).ConfigureAwait(false);
            string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            MuxAssert.AreEqual(expected, (int)response.StatusCode, method + " " + path + ": " + text);
            if (String.IsNullOrWhiteSpace(text)) return default;
            using JsonDocument doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static async Task<string> ReceiveUntilAsync(ClientWebSocket ws, string eventType, CancellationToken ct)
        {
            Stopwatch waited = Stopwatch.StartNew();
            while (waited.Elapsed < TimeSpan.FromSeconds(10))
            {
                string frame = await ReceiveTextAsync(ws, ct).ConfigureAwait(false);
                if (frame.Contains("\"eventType\":\"" + eventType + "\"", StringComparison.Ordinal)) return frame;
            }

            MuxAssert.Fail("no " + eventType + " frame within 10 seconds");
            return string.Empty;
        }

        private static async Task<string> ReceiveTextAsync(ClientWebSocket ws, CancellationToken ct)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            byte[] buffer = new byte[65536];
            using MemoryStream message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                message.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);
            return Encoding.UTF8.GetString(message.ToArray());
        }

        private static async Task SubmitAndWaitAsync(HeadlessBackend backend, MuxTuiApp app, string command, string expected, CancellationToken ct)
        {
            backend.FeedInput(command + "\r");
            app.PumpInputOnce();
            for (int i = 0; i < 200; i++)
            {
                if (string.Join("\n", app.TranscriptSnapshot()).Contains(expected, StringComparison.Ordinal)) return;
                await Task.Delay(50, ct).ConfigureAwait(false);
            }

            MuxAssert.Fail("'" + command + "' did not show '" + expected + "'. Transcript: " + string.Join("\n", app.TranscriptSnapshot()));
        }

        private static async IAsyncEnumerable<AgentEvent> EchoRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new AssistantTextEvent { Text = "Echo: " + prompt };
            yield return new RunCompletedEvent { RunId = Guid.NewGuid().ToString("N"), Status = "completed", IterationsCompleted = 1, DurationMs = 1 };
        }

        #endregion
    }
}
