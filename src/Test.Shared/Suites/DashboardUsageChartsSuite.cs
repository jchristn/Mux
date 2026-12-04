namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Sockets;
    using System.Text;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Server;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the usage charts shared by the clients: the chart strings the desktop takes from the
    /// shared <see cref="DashboardStrings"/> catalog in every locale, CSV parity between Mux.Core's
    /// <see cref="UsageCsv"/> and the VS Code charts, and a live server over a seeded store answering each call the
    /// charts make. The web dashboard's usage page is covered by its own tests in <c>dashboard/</c>.
    /// </summary>
    public static class DashboardUsageChartsSuite
    {
        #region Private-Members

        private const string SuiteId = "DashboardUsageCharts";

        private static readonly string[] _NewKeys =
        {
            "us.range", "us.r.hour", "us.r.day", "us.r.week", "us.r.month", "us.r.quarter", "us.r.year", "us.r.all",
            "us.r.hour.tip", "us.r.day.tip", "us.r.week.tip", "us.r.month.tip", "us.r.quarter.tip", "us.r.year.tip", "us.r.all.tip",
            "us.t.calls", "us.t.tokens", "us.t.split", "us.t.cost", "us.t.latency", "us.t.ttft", "us.t.stream", "us.t.throughput", "us.t.breakdown", "us.t.heatmap",
            "us.dim", "us.dim.tip", "us.dim.model", "us.dim.endpoint", "us.dim.provider", "us.dim.callkind",
            "us.other", "us.s.succeeded", "us.s.failed", "us.s.prompt", "us.s.cached", "us.s.output", "us.s.cost",
            "us.errorRate", "us.total", "us.calls", "us.failures", "us.noFailures", "us.empty", "us.bd.line",
            "us.drill", "us.drill.clear", "us.drill.hint", "us.chart.aria",
            "us.hm.none", "us.hm.less", "us.hm.more", "us.hm.quartile",
            "us.hm.axes", "us.hm.x.5m", "us.hm.x.1h", "us.hm.x.1d", "us.hm.x.halfday", "us.hm.x.1w", "us.hm.x.month", "us.hm.x.period",
            "us.hm.y.minute", "us.hm.y.minuteofhour", "us.hm.y.hours", "us.hm.y.clock", "us.hm.y.weekday", "us.hm.y.week", "us.hm.y.weeks", "us.hm.hint",
            "us.t.by", "us.metric", "us.metric.tip", "us.m.tokens", "us.m.calls", "us.m.cost",
            "us.mode.tip", "us.mode.bars", "us.mode.lines",
            "us.exp.csv", "us.exp.csv.tip", "us.exp.png", "us.exp.png.tip", "us.exp.none", "us.exp.saved"
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the dashboard usage-charts suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Usage charts: shared strings, CSV parity with Mux.Core, and the usage API",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(SuiteId, "Localized", "Every usage-chart string the desktop shares is in DashboardStrings for every locale, with real translations", (CancellationToken ct) =>
                    {
                        Dictionary<string, Dictionary<string, string>> catalog = DashboardStrings.Build();
                        MuxAssert.AreEqual(11, DashboardStrings.Locales.Count, "eleven locales");
                        foreach (string key in _NewKeys)
                        {
                            foreach (string locale in DashboardStrings.Locales)
                            {
                                MuxAssert.IsTrue(catalog[locale].TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value), locale + ":" + key);
                            }
                        }

                        foreach (string key in new[] { "us.failures", "us.noFailures", "us.empty", "us.drill.hint", "us.r.quarter", "us.dim.callkind", "us.m.calls", "us.mode.lines", "us.exp.csv", "us.exp.png", "us.exp.none", "us.metric.tip" })
                        {
                            foreach (string locale in DashboardStrings.Locales)
                            {
                                if (locale == "en") continue;
                                MuxAssert.AreNotEqual(catalog["en"][key], catalog[locale][key], locale + ":" + key + " is translated");
                            }
                        }

                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "CsvMatchesCore", "Mux.Core's UsageCsv handles a DST change and formula-like cells, and the VS Code CSV (when it is compiled) is byte-identical to it for every chart (node part skipped without node)", (CancellationToken ct) =>
                    {
                        // Four six-hour buckets across the end of US daylight saving time (2026-11-01 06:00 UTC).
                        TimeZoneInfo? zone = null;
                        string tz = "America/New_York";
                        try { zone = TimeZoneInfo.FindSystemTimeZoneById(tz); }
                        catch (Exception) { tz = "UTC"; zone = TimeZoneInfo.Utc; }
                        long t0 = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), width = 6 * 3_600_000L;
                        double[] costs = { 0.1234567, 1.5, 0.0000004, 2.0000005 };
                        List<UsageBucket> buckets = new List<UsageBucket>();
                        for (int i = 0; i < 4; i++)
                        {
                            UsageMetrics m = new UsageMetrics { Calls = 10 + i, Errors = i, InputTokens = 1000 * (i + 1), CachedTokens = 100 * i, OutputTokens = 50 + i, CostUsd = costs[i] };
                            m.TotalTokens = m.InputTokens + m.OutputTokens;
                            UsageDistribution d = i == 2 ? new UsageDistribution() : new UsageDistribution { Min = 1.25, Avg = 10.0 / 3, P95 = 40, P99 = 41.5, Max = 99.9999999, Count = 3 + i };
                            m.TotalMsDist = d; m.TtftMsDist = d; m.StreamMsDist = d; m.ThroughputDist = d;
                            buckets.Add(new UsageBucket { BucketStartUnixMs = t0 + (i * width), Metrics = m });
                        }

                        UsageSeries Series(string key, bool other, int scale)
                        {
                            UsageSeries s = new UsageSeries { Key = key, IsOther = other };
                            for (int i = 0; i < 4; i++)
                            {
                                s.Buckets.Add(new UsageBucket { BucketStartUnixMs = t0 + (i * width), Metrics = new UsageMetrics { Calls = scale + i, TotalTokens = (scale * 100) + i, CostUsd = (scale * 0.01) + (i / 3.0) } });
                            }

                            return s;
                        }

                        List<UsageSeries> split = new List<UsageSeries> { Series("gpt-4o, mini", false, 7), Series(" spaced", false, 5), Series("=say \"hi\"", false, 3), Series("Other", true, 1) };
                        UsageBreakdownRow Row(string value, long calls, long input, double cost)
                        {
                            UsageMetrics m = new UsageMetrics { Calls = calls, Errors = calls / 3, InputTokens = input, CachedTokens = input / 4, OutputTokens = input / 10, CostUsd = cost };
                            m.TotalTokens = m.InputTokens + m.OutputTokens;
                            return new UsageBreakdownRow { Value = value, Metrics = m };
                        }

                        // Rows already in the chart's Tokens order (total tokens descending).
                        List<UsageBreakdownRow> breakdown = new List<UsageBreakdownRow> { Row("Primary", 40, 90_000, 1.75), Row("compaction, summary", 9, 12_000, 0.0125), Row("-title", 3, 800, 0.0000015) };
                        long now = t0 + (2L * 86_400_000L) + (13L * 3_600_000L);
                        UsageHeatmap heatmap = new UsageHeatmap(UsageHeatmapLayout.Compute(UsageRange.Week, now, (int)zone.GetUtcOffset(DateTimeOffset.FromUnixTimeMilliseconds(now)).TotalMinutes));
                        for (int i = 0; i < heatmap.TotalTokens.Length; i++) { heatmap.TotalTokens[i] = (i * 37) % 11 * 100; heatmap.Calls[i] = (i * 7) % 5; }
                        long from = t0 - 3_600_000L, to = t0 + (4 * width);
                        List<long> starts = buckets.Select(b => b.BucketStartUnixMs).ToList();

                        Dictionary<string, string> expected = new Dictionary<string, string>
                        {
                            ["calls"] = UsageCsv.Calls(buckets, width, zone),
                            ["tokens"] = UsageCsv.Tokens(buckets, width, zone),
                            ["cost"] = UsageCsv.Cost(buckets, width, zone),
                            ["latency"] = UsageCsv.Distribution(buckets, width, m => m.TotalMsDist, zone),
                            ["ttft"] = UsageCsv.Distribution(buckets, width, m => m.TtftMsDist, zone),
                            ["streaming"] = UsageCsv.Distribution(buckets, width, m => m.StreamMsDist, zone),
                            ["throughput"] = UsageCsv.Distribution(buckets, width, m => m.ThroughputDist, zone),
                            ["split:tokens"] = UsageCsv.Split(starts, width, split, "tokens", zone),
                            ["split:calls"] = UsageCsv.Split(starts, width, split, "calls", zone),
                            ["split:cost"] = UsageCsv.Split(starts, width, split, "cost", zone),
                            ["breakdown"] = UsageCsv.UsageBy(from, to, "callkind", breakdown, zone),
                            ["heatmap"] = UsageCsv.Heatmap(heatmap, zone)
                        };
                        double[] numbers = { 0, -0.0, 1, -1, 12345678901, 0.1, 0.1234565, 0.0000005, 0.0000004, -2.5, 1e-7, 123.4560001, 2.0000005, 99.9999999, double.NaN, double.PositiveInfinity, 1.0 / 3 };
                        string[] cells = { "plain", "a,b", "say \"hi\"", " lead", "trail\t", "line\nbreak", "cr\r", "", "Other", "=HYPERLINK(1)", "-x", "-", "-3.5", "-.5", "=a,b", "\tx", "+1", "@me", "\rx", "a=b", "-\u0663" };

                        JsonSerializerOptions json = new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
                        string fixture = JsonSerializer.Serialize(new { buckets, split, breakdown, heatmap, from, to, numbers, cells }, json);
                        string camelFixture = JsonSerializer.Serialize(new { buckets, split, breakdown, heatmap }, new JsonSerializerOptions(json) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                        MuxAssert.Contains("\n2026-10-31T20:00:00-04:00,2026-11-01T01:00:00-05:00,", expected["calls"], "a daylight-time bucket ending in standard time");
                        MuxAssert.Contains("\n2026-11-01T01:00:00-05:00,2026-11-01T07:00:00-05:00,", expected["calls"], "the next bucket starts in standard time");
                        MuxAssert.Contains("\"gpt-4o, mini\",\" spaced\",\"'=say \"\"hi\"\"\",Other\n", expected["split:tokens"], "quoted and formula-guarded series headers, Other last");
                        MuxAssert.Contains(",'-title,", expected["breakdown"], "a formula-like value gets an apostrophe");

                        string vscodeModule = Path.Combine(FindRepoRoot(), "src", "Mux.VSCode", "out", "src", "manage", "usageCharts.js");
                        string? node = FindOnPath("node");
                        if (node == null || !File.Exists(vscodeModule)) return Task.CompletedTask;

                        string js = "var F=JSON.parse(" + JsonSerializer.Serialize(fixture) + ",function(k,v){return v===\"NaN\"?NaN:(v===\"Infinity\"?Infinity:v);});"
                            + "var C=JSON.parse(" + JsonSerializer.Serialize(camelFixture) + ",function(k,v){return v===\"NaN\"?NaN:(v===\"Infinity\"?Infinity:v);});"
                            + "var vs={},cases=[['calls','calls','tokens'],['tokens','tokens','tokens'],['cost','cost','tokens'],['latency','latency','tokens'],['ttft','ttft','tokens'],['streaming','streaming','tokens'],['throughput','throughput','tokens'],"
                            + "['split:tokens','split','tokens'],['split:calls','split','calls'],['split:cost','split','cost'],['breakdown','breakdown','tokens'],['heatmap','heatmap','tokens']];"
                            + "var U=require(" + JsonSerializer.Serialize(vscodeModule) + ");cases.forEach(function(c){var tb=U.usageCsvTable(c[1],{range:'all',metric:c[2],dimension:'callkind',buckets:C.buckets,split:C.split,breakdown:C.breakdown,heatmap:C.heatmap,fromUnixMs:F.from,toUnixMs:F.to});vs[c[0]]=tb?U.usageCsv(tb.header,tb.rows):null;});"
                            + "vs.numbers=F.numbers.map(U.csvNumber);vs.cells=F.cells.map(U.csvField);console.log(JSON.stringify(vs));";
                        using JsonDocument doc = JsonDocument.Parse(RunNode(node, js, tz));
                        JsonElement got = doc.RootElement;
                        foreach (KeyValuePair<string, string> pair in expected)
                        {
                            MuxAssert.AreEqual(pair.Value, got.GetProperty(pair.Key).GetString(), "VS Code " + pair.Key + " CSV matches UsageCsv");
                        }

                        MuxAssert.AreEqual(string.Join("|", numbers.Select(UsageCsv.FormatNumber)), string.Join("|", got.GetProperty("numbers").EnumerateArray().Select(e => e.GetString())), "VS Code numbers match FormatNumber");
                        MuxAssert.AreEqual(string.Join("|", cells.Select(UsageCsv.Escape)), string.Join("|", got.GetProperty("cells").EnumerateArray().Select(e => e.GetString())), "VS Code cells match Escape");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "LiveServerServesChartsAndDrillWindow", "A live server over a seeded store answers every call the usage charts make, including a bucket window", (CancellationToken ct) =>
                    {
                        string dir = Path.Combine(Path.GetTempPath(), "mux_dashusage_" + Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(dir);
                        try
                        {
                            using SqliteUsageStore store = new SqliteUsageStore(Path.Combine(dir, "usage.db"), 90, 5_000_000);
                            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            UsageEvent failed = Event(now - 3000, "claude-opus", "anthropic-endpoint");
                            failed.Success = false;
                            failed.ErrorCode = "http_429";
                            UsageEvent old = Event(now - (40L * 86_400_000L), "gpt-4o", "openai-endpoint");
                            store.InsertBatchAsync(new List<UsageEvent> { Event(now - 1000, "gpt-4o", "openai-endpoint"), failed, old }, ct).GetAwaiter().GetResult();
                            UsageQueryService query = new UsageQueryService(store, () => new PricingTable { Version = "t", Models = new Dictionary<string, ModelPricing>(StringComparer.OrdinalIgnoreCase) });

                            RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "usagekey" };
                            MuxServer? server = null;
                            int port = 0;
                            for (int attempt = 0; attempt < 10 && server == null; attempt++)
                            {
                                port = FreeLoopbackPort();
                                rest.Port = port;
                                MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(Path.Combine(dir, "sessions")), () => new List<EndpointConfig>(), null, query, null);
                                try { candidate.Start(); server = candidate; }
                                catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                            }

                            MuxAssert.IsNotNull(server, "server bound");
                            string baseUrl = "http://127.0.0.1:" + port;
                            try
                            {
                                using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) }; http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "usagekey");
                                using (JsonDocument heat = JsonDocument.Parse(GetWithRetry(http, baseUrl + "/v3.0/api/usage/heatmap?range=week&tzOffsetMinutes=300&endpoint=anthropic-endpoint")))
                                {
                                    JsonElement layout = heat.RootElement.GetProperty("layout");
                                    MuxAssert.AreEqual(-300, layout.GetProperty("utcOffsetMinutes").GetInt32(), "JavaScript offset applied");
                                    MuxAssert.AreEqual(7, layout.GetProperty("columns").GetInt32(), "week day columns");
                                    MuxAssert.AreEqual(12, layout.GetProperty("rows").GetInt32(), "week two-hour rows");
                                    long calls = 0;
                                    foreach (JsonElement v in heat.RootElement.GetProperty("calls").EnumerateArray()) calls += v.GetInt64();
                                    MuxAssert.AreEqual(1L, calls, "endpoint filter applies to the heatmap");
                                }

                                using (JsonDocument errors = JsonDocument.Parse(GetWithRetry(http, baseUrl + "/v3.0/api/usage/errors?range=day")))
                                {
                                    MuxAssert.AreEqual("http_429", errors.RootElement.GetProperty("items")[0].GetProperty("errorCode").GetString(), "failure reason");
                                }

                                using (JsonDocument split = JsonDocument.Parse(GetWithRetry(http, baseUrl + "/v3.0/api/usage/timeseries/split?range=quarter&dimension=provider&top=6")))
                                {
                                    MuxAssert.AreEqual(91, split.RootElement.GetProperty("items")[0].GetProperty("buckets").GetArrayLength(), "quarter split buckets");
                                }

                                using (JsonDocument bd = JsonDocument.Parse(GetWithRetry(http, baseUrl + "/v3.0/api/usage/breakdown?range=all&dimension=model")))
                                {
                                    MuxAssert.AreEqual(2, bd.RootElement.GetProperty("totalCount").GetInt32(), "two models over all time");
                                }

                                using (JsonDocument all = JsonDocument.Parse(GetWithRetry(http, baseUrl + "/v3.0/api/usage/events?range=all&pageNumber=1&pageSize=500")))
                                {
                                    MuxAssert.AreEqual(3L, all.RootElement.GetProperty("totalCount").GetInt64(), "all calls without a window");
                                }

                                // The drill-down window for the newest day bucket: explicit from/to win over the range.
                                using (JsonDocument series = JsonDocument.Parse(GetWithRetry(http, baseUrl + "/v3.0/api/usage/timeseries?range=day")))
                                {
                                    JsonElement items = series.RootElement.GetProperty("items");
                                    long width = items[1].GetProperty("bucketStartUnixMs").GetInt64() - items[0].GetProperty("bucketStartUnixMs").GetInt64();
                                    MuxAssert.AreEqual(900_000L, width, "day bucket width");
                                    long from = now - 3000 - ((now - 3000) % width);
                                    long to = from + width - 1;
                                    using JsonDocument window = JsonDocument.Parse(GetWithRetry(http, baseUrl + "/v3.0/api/usage/events?fromUtc=" + Uri.EscapeDataString(DateTimeOffset.FromUnixTimeMilliseconds(from).ToString("o")) + "&toUtc=" + Uri.EscapeDataString(DateTimeOffset.FromUnixTimeMilliseconds(to + 1).ToString("o")) + "&endpoint=anthropic-endpoint&pageNumber=1&pageSize=500"));
                                    MuxAssert.AreEqual(1L, window.RootElement.GetProperty("totalCount").GetInt64(), "the bucket's calls with the endpoint filter");
                                    MuxAssert.AreEqual("http_429", window.RootElement.GetProperty("items")[0].GetProperty("errorCode").GetString(), "the failed call");
                                }
                            }
                            finally
                            {
                                server!.Dispose();
                            }
                        }
                        finally
                        {
                            TryDeleteDirectory(dir);
                        }

                        return Task.CompletedTask;
                    })
                });
        }

        #endregion

        #region Private-Methods

        // Runs a script under node (optionally in a time zone) and returns its standard output.
        private static string RunNode(string node, string script, string? timeZone)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux_dashcsv_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "run.js");
                File.WriteAllText(file, script);
                ProcessStartInfo info = new ProcessStartInfo(node) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
                info.ArgumentList.Add(file);
                if (timeZone != null) info.Environment["TZ"] = timeZone;
                using Process process = Process.Start(info)!;
                Task<string> error = process.StandardError.ReadToEndAsync();
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(30000);
                MuxAssert.AreEqual(0, process.ExitCode, "node script runs: " + error.Result);
                return output.Trim();
            }
            finally
            {
                TryDeleteDirectory(dir);
            }
        }

        // The repository root: the nearest parent of the working or base directory that holds src/Mux.Server.
        private static string FindRepoRoot()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                for (DirectoryInfo? d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    if (Directory.Exists(Path.Combine(d.FullName, "src", "Mux.Server"))) return d.FullName;
                }
            }

            return Directory.GetCurrentDirectory();
        }

        private static UsageEvent Event(long ts, string model, string endpoint)
        {
            return new UsageEvent
            {
                TimestampUnixMs = ts,
                CallKind = UsageCallKindEnum.Primary,
                Command = "test",
                EndpointName = endpoint,
                AdapterType = model.StartsWith("gpt", StringComparison.Ordinal) ? "openai" : "anthropic",
                Model = model,
                InputTokens = 1000,
                OutputTokens = 200,
                TotalTokens = 1200,
                TimeToFirstTokenMs = 40,
                StreamingMs = 200,
                TotalMs = 240,
                TokensPerSecond = 10.0,
                Success = true
            };
        }

        private static string GetWithRetry(HttpClient http, string url)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    HttpResponseMessage r = http.GetAsync(url).GetAwaiter().GetResult();
                    if (r.IsSuccessStatusCode) return r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                }
                catch (Exception)
                {
                }

                Thread.Sleep(50);
            }

            return string.Empty;
        }

        private static int FreeLoopbackPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static string? FindOnPath(string executable)
        {
            string[] names = OperatingSystem.IsWindows() ? new[] { executable + ".exe", executable + ".cmd" } : new[] { executable };
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
            {
                foreach (string name in names)
                {
                    string candidate = Path.Combine(directory, name);
                    if (!string.IsNullOrWhiteSpace(directory) && File.Exists(candidate)) return candidate;
                }
            }

            return null;
        }

        private static void TryDeleteDirectory(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (Exception)
            {
            }
        }

        #endregion
    }
}
