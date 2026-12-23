namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Pricing;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for pricing refresh: on-demand refresh against a fake Weathertop on 127.0.0.1 (cache written,
    /// status recorded, last good prices kept on malformed, empty, offline, or rate-limited answers), staleness and
    /// back-off windows, the background refresh that never blocks a caller and starts at most once at a time, the
    /// <see cref="PricingRefreshService.Refreshed"/> event, and concurrent refreshes.
    /// </summary>
    public static class PricingRefreshSuite
    {
        #region Private-Members

        private const string SuiteId = "PricingRefresh";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the pricing refresh suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the refresh cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>();
            void Add(string id, string name, Func<CancellationToken, Task> body)
            {
                cases.Add(new TestCaseDescriptor(SuiteId, id, name, body));
            }

            Add("RefreshCachesAndRecordsStatus", "A refresh caches the snapshot, records success, and the effective table uses it", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop(fake.Url);
                PricingRefreshResult result = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.Success, "success: " + result.Message);
                MuxAssert.AreEqual(8, result.ModelCount, "anthropic and openai cards");
                MuxAssert.IsNotNull(result.FetchedUtc, "fetched time");
                MuxAssert.IsNotNull(context.Cache.Load("weathertop"), "cached");
                PricingRefreshStatus status = context.Cache.LoadStatus("weathertop");
                MuxAssert.IsNotNull(status.LastSuccessUtc, "success recorded");
                MuxAssert.IsNull(status.LastError, "no error");
                PricingSourceStatus source = context.Service.GetStatus();
                MuxAssert.IsFalse(source.Stale, "fresh");
                MuxAssert.IsFalse(source.UsingFallback, "using provider prices");
                MuxAssert.AreEqual(8, source.ProviderModelCount, "count");
                MuxAssert.AreEqual(fake.Url, source.SourceUrl, "source url");
                MuxAssert.AreEqual(4.0, context.Service.Effective().Table.Models["claude-opus-5-5"].InputPerMTok, "provider price applies");
            });
            Add("MalformedAnswerKeepsLastGoodCache", "A malformed answer fails the refresh, records the error, and leaves the cached file byte for byte", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop(fake.Url);
                MuxAssert.IsTrue((await context.Service.RefreshAsync(ct).ConfigureAwait(false)).Success, "first refresh");
                string before = File.ReadAllText(context.Cache.SnapshotPath("weathertop"));
                fake.Set(FakeWeathertopServer.RatesKey("openai"), FakeWeathertopReply.Json("{\"rates\":[{\"model\":\"x\",\"version\":{\"prices\":[{\"dimension\":\"input_tokens\",\"unit\":\"tokens\",\"per\":1000000,\"price\":\"-5\"}]}}]}"));
                PricingRefreshResult failed = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.IsFalse(failed.Success, "failed");
                MuxAssert.AreEqual("malformed", failed.ErrorCode, "code");
                MuxAssert.AreEqual(before, File.ReadAllText(context.Cache.SnapshotPath("weathertop")), "cache untouched, even though anthropic answered");
                PricingSourceStatus status = context.Service.GetStatus();
                MuxAssert.AreEqual("malformed", status.LastErrorCode, "status code");
                MuxAssert.IsNotNull(status.LastSuccessUtc, "last success kept");
                MuxAssert.AreEqual(4.0, context.Service.Effective().Table.Models["claude-opus-5-5"].InputPerMTok, "still priced from the last good snapshot");
            });
            Add("EmptyAnswerKeepsLastGoodCache", "An answer with no token prices fails as empty and keeps the cache", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop(fake.Url, new[] { "anthropic" });
                await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json("{\"as_of\":\"2026-12-22\",\"rates\":[]}"));
                PricingRefreshResult failed = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual("empty", failed.ErrorCode, "code");
                MuxAssert.AreEqual(4, context.Cache.Load("weathertop")!.Models.Count, "old snapshot kept");
            });
            Add("OfflineKeepsLastSnapshot", "When Weathertop is unreachable the refresh fails as network and pricing keeps the last snapshot", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                using (FakeWeathertopServer fake = new FakeWeathertopServer())
                {
                    context.UseWeathertop(fake.Url);
                    MuxAssert.IsTrue((await context.Service.RefreshAsync(ct).ConfigureAwait(false)).Success, "online refresh");
                }

                PricingRefreshResult offline = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual("network", offline.ErrorCode, "network");
                EffectivePricing effective = context.Service.Effective();
                MuxAssert.IsFalse(effective.UsingFallback, "not falling back to the file");
                MuxAssert.AreEqual(PricingEntrySourceEnum.Provider, effective.Sources["claude-opus-5-5"], "provider prices");
            });
            Add("RateLimitedRefreshKeepsCache", "A refresh that stays rate-limited fails as rate_limited and keeps the cache", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop(fake.Url, new[] { "anthropic" });
                await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.RateLimited("600"));
                PricingRefreshResult limited = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual("rate_limited", limited.ErrorCode, "code");
                MuxAssert.IsNotNull(context.Cache.Load("weathertop"), "cache kept");
            });
            Add("FallbackAndWarningsReachStatus", "Fallback providers and warnings from the fetch reach the result, status, and notices", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext(activate: false);
                fake.Set("GET /v1/providers", FakeWeathertopReply.Json("{\"providers\":[{\"id\":\"anthropic\",\"fallback\":true,\"warnings\":[\"page moved\"]}]}"));
                context.UseWeathertop(fake.Url, new[] { "anthropic", "nope" });
                PricingRefreshResult result = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual("anthropic", result.FallbackProviders.Single(), "fallback in result");
                MuxAssert.IsTrue(result.Warnings.Any(w => w.Contains("'nope'", StringComparison.Ordinal)), "unknown provider warning");
                PricingSourceStatus status = context.Service.GetStatus();
                MuxAssert.AreEqual("anthropic", status.FallbackProviders.Single(), "fallback in status");
                MuxAssert.IsTrue(status.Notices.Any(n => n.Contains("fallback", StringComparison.Ordinal)), "notice");
            });
            Add("FileAndUnknownSourcesDoNotFetch", "Refreshing the file source is skipped; an unknown source fails with unknown_source", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingRefreshResult file = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.IsTrue(file.Skipped && file.Success, "skipped");
                context.WriteSettings((PricingSettings p) => p.Source = "gone");
                PricingRefreshResult unknown = await context.Service.RefreshAsync(ct).ConfigureAwait(false);
                MuxAssert.IsFalse(unknown.Success, "failed");
                MuxAssert.AreEqual("unknown_source", unknown.ErrorCode, "code");
            });
            Add("StalenessWindow", "A snapshot is stale at the refresh interval and when missing", (CancellationToken ct) =>
            {
                PricingSettings settings = new PricingSettings { RefreshHours = 24 };
                DateTime now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
                MuxAssert.IsTrue(PricingRefreshService.IsStale(settings, null, now), "missing");
                MuxAssert.IsFalse(PricingRefreshService.IsStale(settings, new PricingSnapshot { FetchedUtc = now.AddHours(-23) }, now), "23 hours");
                MuxAssert.IsTrue(PricingRefreshService.IsStale(settings, new PricingSnapshot { FetchedUtc = now.AddHours(-24) }, now), "24 hours");
                settings.RefreshHours = 1;
                MuxAssert.IsTrue(PricingRefreshService.IsStale(settings, new PricingSnapshot { FetchedUtc = now.AddMinutes(-61) }, now), "1 hour interval");
                return Task.CompletedTask;
            });
            Add("BackoffWindow", "After a failure, background refresh waits min(15 minutes, interval); success clears it", (CancellationToken ct) =>
            {
                PricingSettings settings = new PricingSettings { RefreshHours = 24 };
                DateTime now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
                PricingRefreshStatus failed = new PricingRefreshStatus { LastAttemptUtc = now.AddMinutes(-5), LastError = "boom" };
                MuxAssert.IsTrue(PricingRefreshService.IsBackingOff(settings, failed, now), "5 minutes after a failure");
                failed.LastAttemptUtc = now.AddMinutes(-16);
                MuxAssert.IsFalse(PricingRefreshService.IsBackingOff(settings, failed, now), "16 minutes after");
                MuxAssert.IsFalse(PricingRefreshService.IsBackingOff(settings, new PricingRefreshStatus { LastAttemptUtc = now }, now), "success never backs off");
                MuxAssert.IsFalse(PricingRefreshService.IsBackingOff(settings, new PricingRefreshStatus(), now), "never attempted");
                return Task.CompletedTask;
            });
            Add("BackgroundRefreshNeverBlocks", "Loading prices with a stale snapshot returns at once, starts one background refresh, and later loads use it", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext();
                FakeWeathertopReply slow = FakeWeathertopReply.Json(FakeWeathertopServer.Fixture("rates-anthropic.json"));
                slow.Delay = TimeSpan.FromSeconds(2);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), slow);
                context.UseWeathertop(fake.Url, new[] { "anthropic" }, autoRefresh: true);
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["mine"] = new ModelPricing(1, 1, 1) });
                long before = PricingRefreshService.BackgroundStarts;
                Stopwatch watch = Stopwatch.StartNew();
                PricingTable first = SettingsLoader.LoadPricing();
                watch.Stop();
                MuxAssert.IsTrue(watch.ElapsedMilliseconds < 1500, "returned in " + watch.ElapsedMilliseconds + " ms while the fetch takes 2 s");
                MuxAssert.IsTrue(first.Models.ContainsKey("mine"), "file prices meanwhile");
                MuxAssert.AreEqual(before + 1, PricingRefreshService.BackgroundStarts, "one background start");
                SettingsLoader.LoadPricing();
                SettingsLoader.LoadPricing();
                MuxAssert.AreEqual(before + 1, PricingRefreshService.BackgroundStarts, "no second start while one runs");
                MuxAssert.IsTrue(context.Service.GetStatus().Refreshing, "status says refreshing");
                await WaitAsync(() => context.Cache.Load("weathertop") != null && !PricingRefreshService.IsRefreshing(context.Directory, "weathertop"), ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4.0, SettingsLoader.LoadPricing().Models["claude-opus-5-5"].InputPerMTok, "next load uses the new prices");
                MuxAssert.AreEqual(before + 1, PricingRefreshService.BackgroundStarts, "fresh snapshot starts nothing");
                MuxAssert.AreEqual(1, fake.Count(FakeWeathertopServer.RatesKey("anthropic")), "fetched once");
            });
            Add("BackgroundRefreshBacksOffAfterFailure", "A failed background refresh is not retried on every load", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                using PricingTestContext context = new PricingTestContext();
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Problem(500, "internal_error", "down"));
                context.UseWeathertop(fake.Url, new[] { "anthropic" }, autoRefresh: true);
                long before = PricingRefreshService.BackgroundStarts;
                SettingsLoader.LoadPricing();
                await WaitAsync(() => context.Cache.LoadStatus("weathertop").LastError != null && !PricingRefreshService.IsRefreshing(context.Directory, "weathertop"), ct).ConfigureAwait(false);
                SettingsLoader.LoadPricing();
                SettingsLoader.LoadPricing();
                MuxAssert.AreEqual(before + 1, PricingRefreshService.BackgroundStarts, "backed off");
                MuxAssert.AreEqual("internal_error", context.Service.GetStatus().LastErrorCode, "error recorded");
            });
            Add("BackgroundRefreshRespectsSwitches", "No background refresh with autoRefresh off, the file source, or an unknown source", (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingSettings off = context.UseWeathertop("http://127.0.0.1:9", autoRefresh: false);
                MuxAssert.IsFalse(PricingRefreshService.TriggerIfStale(context.Directory, off), "auto refresh off");
                MuxAssert.IsFalse(PricingRefreshService.TriggerIfStale(context.Directory, new PricingSettings()), "file source");
                MuxAssert.IsFalse(PricingRefreshService.TriggerIfStale(context.Directory, new PricingSettings { Source = "gone" }), "unknown source");
                MuxAssert.IsFalse(PricingRefreshService.TriggerIfStale(string.Empty, off), "no directory");
                return Task.CompletedTask;
            });
            Add("RefreshedEventFires", "Every refresh raises Refreshed with its directory and result; a throwing subscriber is contained", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingProviderRegistry registry = PricingProviderRegistry.CreateDefault();
                TestPricingProvider acme = new TestPricingProvider();
                registry.Register(acme);
                context.WriteSettings((PricingSettings p) => p.Source = acme.Name);
                List<PricingRefreshResult> seen = new List<PricingRefreshResult>();
                EventHandler<PricingRefreshedEventArgs> throwing = (object? sender, PricingRefreshedEventArgs args) => throw new InvalidOperationException("subscriber bug");
                EventHandler<PricingRefreshedEventArgs> recording = (object? sender, PricingRefreshedEventArgs args) =>
                {
                    if (args.ConfigDirectory == context.Directory) lock (seen) seen.Add(args.Result);
                };
                PricingRefreshService.Refreshed += throwing;
                PricingRefreshService.Refreshed += recording;
                try
                {
                    PricingService service = new PricingService(context.Directory, registry);
                    await service.RefreshAsync(ct).ConfigureAwait(false);
                    acme.FailWith = "network";
                    await service.RefreshAsync(ct).ConfigureAwait(false);
                }
                finally
                {
                    PricingRefreshService.Refreshed -= throwing;
                    PricingRefreshService.Refreshed -= recording;
                }

                MuxAssert.AreEqual(2, seen.Count, "two events");
                MuxAssert.IsTrue(seen[0].Success, "first succeeded");
                MuxAssert.AreEqual("network", seen[1].ErrorCode, "second failed");
            });
            Add("ConcurrentRefreshesSerialize", "Concurrent refreshes of one source run one at a time and leave a valid cache", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingProviderRegistry registry = PricingProviderRegistry.CreateDefault();
                TestPricingProvider acme = new TestPricingProvider { FetchDelay = TimeSpan.FromMilliseconds(100) };
                registry.Register(acme);
                context.WriteSettings((PricingSettings p) => p.Source = acme.Name);
                PricingService service = new PricingService(context.Directory, registry);
                PricingRefreshResult[] results = await Task.WhenAll(Enumerable.Range(0, 5).Select((int _) => service.RefreshAsync(ct))).ConfigureAwait(false);
                MuxAssert.IsTrue(results.All(r => r.Success), "all succeeded");
                MuxAssert.AreEqual(5, acme.Fetches, "each ran");
                MuxAssert.AreEqual(2, context.Cache.Load(acme.Name)!.Models.Count, "valid cache");
            });
            Add("CancelledRefreshKeepsCache", "Cancelling a refresh surfaces cancellation and keeps the cache", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingProviderRegistry registry = PricingProviderRegistry.CreateDefault();
                TestPricingProvider acme = new TestPricingProvider();
                registry.Register(acme);
                context.WriteSettings((PricingSettings p) => p.Source = acme.Name);
                PricingService service = new PricingService(context.Directory, registry);
                await service.RefreshAsync(ct).ConfigureAwait(false);
                acme.FetchDelay = TimeSpan.FromSeconds(5);
                using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromMilliseconds(100));
                bool cancelled = false;
                try
                {
                    await service.RefreshAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }

                MuxAssert.IsTrue(cancelled, "cancelled");
                MuxAssert.IsNotNull(context.Cache.Load(acme.Name), "cache kept");
            });

            return new TestSuiteDescriptor(SuiteId, "Pricing refresh: cache, failures, background refresh, events", cases);
        }

        #endregion

        #region Private-Methods

        private static async Task WaitAsync(Func<bool> condition, CancellationToken ct)
        {
            for (int i = 0; i < 200; i++)
            {
                if (condition()) return;
                await Task.Delay(50, ct).ConfigureAwait(false);
            }

            MuxAssert.Fail("condition not met within 10 seconds");
        }

        #endregion
    }
}
