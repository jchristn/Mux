namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Pricing;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the pricing provider abstraction: the registry (a third provider is one class plus one
    /// registration), the snapshot cache (atomic, never replaced by malformed or empty data, corrupt files ignored), the
    /// effective table (file source unchanged, defaults, provider prices, overrides winning or losing, seeded defaults
    /// not counted as overrides, adapter preference, fallbacks with notices), dated model ids, the pricing settings group
    /// (normalized, clamped, and round-tripped through <see cref="SettingsLoader"/>), and <see cref="PricingService"/>.
    /// </summary>
    public static class PricingProviderSuite
    {
        #region Private-Members

        private const string SuiteId = "PricingProvider";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the pricing provider suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the pricing provider cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>();
            void Add(string id, string name, Func<CancellationToken, Task> body)
            {
                cases.Add(new TestCaseDescriptor(SuiteId, id, name, body));
            }

            // --- registry ---
            Add("DefaultRegistryHasFileAndWeathertop", "The default registry holds file (local) and weathertop (remote, estimates)", (CancellationToken ct) =>
            {
                PricingProviderRegistry registry = PricingProviderRegistry.CreateDefault();
                MuxAssert.AreEqual("file,weathertop", String.Join(",", registry.Names), "names in order");
                MuxAssert.IsFalse(registry.Get("file").IsRemote, "file is local");
                MuxAssert.IsTrue(registry.Get("weathertop").IsRemote, "weathertop is remote");
                MuxAssert.IsTrue(registry.Get("WEATHERTOP").SupportsEstimates, "case-insensitive lookup");
                MuxAssert.AreEqual("unknown_source", MuxAssert.Throws<PricingProviderException>(() => registry.Get("nope"), "unknown").Code, "unknown code");
                MuxAssert.IsNull(registry.Find(null), "null finds nothing");
                return Task.CompletedTask;
            });
            Add("RegisterValidatesAndReplaces", "Register rejects bad names and nulls, and a second provider with the same name replaces the first", (CancellationToken ct) =>
            {
                PricingProviderRegistry registry = new PricingProviderRegistry();
                MuxAssert.Throws<ArgumentNullException>(() => registry.Register(null!), "null");
                foreach (string bad in new[] { "", "Upper", "-lead", "has space", "a/b", new string('a', 41) })
                {
                    MuxAssert.Throws<ArgumentException>(() => registry.Register(new TestPricingProvider { Name = bad }), "rejects '" + bad + "'");
                }

                TestPricingProvider first = new TestPricingProvider();
                TestPricingProvider second = new TestPricingProvider();
                registry.Register(first);
                registry.Register(second);
                MuxAssert.AreEqual(1, registry.Providers.Count, "replaced, not added");
                MuxAssert.IsTrue(Object.ReferenceEquals(second, registry.Find("acme-prices")), "second wins");
                return Task.CompletedTask;
            });
            Add("ThirdProviderNeedsNoCoreChanges", "A provider defined in the tests is selectable, refreshable, cached, and priced with one registration", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingProviderRegistry registry = PricingProviderRegistry.CreateDefault();
                TestPricingProvider acme = new TestPricingProvider();
                registry.Register(acme);
                PricingService service = new PricingService(context.Directory, registry);
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["local-only"] = new ModelPricing(9, 9, 9) });
                PricingRefreshResult? result = await service.SetSourceAsync("acme-prices", true, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result != null && result.Success, "refreshed on switch");
                MuxAssert.AreEqual(1, acme.Fetches, "fetched once");
                EffectivePricing effective = service.Effective();
                MuxAssert.AreEqual(1.25, effective.Table.Models["acme-large"].InputPerMTok, "acme price applies");
                MuxAssert.AreEqual(PricingEntrySourceEnum.Provider, effective.Sources["acme-large"], "origin provider");
                MuxAssert.AreEqual(9.0, effective.Table.Models["local-only"].InputPerMTok, "pricing.json override kept");
                PricingSourceStatus status = service.GetStatus();
                MuxAssert.IsTrue(status.Known && status.Remote, "known remote source");
                MuxAssert.AreEqual("Acme Prices", status.DisplayName, "display name");
                MuxAssert.AreEqual(2, status.ProviderModelCount, "snapshot count");
                MuxAssert.IsTrue(service.ListProviders().Single(p => p.Name == "acme-prices").Active, "listed as active");
                MuxAssert.IsTrue(File.Exists(context.Cache.SnapshotPath("acme-prices")), "cached under its own name");
            });

            // --- cache ---
            Add("CacheRoundTripsAtomically", "A saved snapshot loads back with every field and leaves no temporary files", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingSnapshot snapshot = Snapshot("weathertop");
                AddEntry(snapshot, "claude-opus-5-5", "anthropic", new ModelPricing(4, 0.2, 20));
                snapshot.Models["claude-opus-5-5"].ByProvider["google-vertex"] = new ModelPricing(4.4, 0.2, 22);
                snapshot.Models["claude-opus-5-5"].Notes.Add("a note");
                snapshot.Warnings.Add("a warning");
                snapshot.FallbackProviders.Add("xai");
                await context.Cache.SaveAsync(snapshot, ct).ConfigureAwait(false);
                PricingSnapshot? loaded = context.Cache.Load("weathertop");
                MuxAssert.IsNotNull(loaded, "loads");
                MuxAssert.AreEqual(4.4, loaded!.Models["CLAUDE-OPUS-5-5"].ByProvider["google-vertex"].InputPerMTok, "case-insensitive models and by-provider prices");
                MuxAssert.AreEqual("a note", loaded.Models["claude-opus-5-5"].Notes.Single(), "notes");
                MuxAssert.AreEqual("a warning", loaded.Warnings.Single(), "warnings");
                MuxAssert.AreEqual("xai", loaded.FallbackProviders.Single(), "fallbacks");
                MuxAssert.AreEqual(snapshot.FetchedUtc, loaded.FetchedUtc, "fetched time");
                string[] stray = Directory.GetFiles(context.Cache.Directory).Where(f => !f.EndsWith(".json", StringComparison.Ordinal)).ToArray();
                MuxAssert.AreEqual(0, stray.Length, "no temporary files: " + String.Join(", ", stray));
            });
            Add("CacheRefusesEmptyAndNameless", "Saving an empty snapshot or one without a valid provider name fails as malformed and writes nothing", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                PricingProviderException empty = await MuxAssert.ThrowsAsync<PricingProviderException>(() => context.Cache.SaveAsync(Snapshot("weathertop"), ct), "empty").ConfigureAwait(false);
                MuxAssert.AreEqual("malformed", empty.Code, "empty code");
                PricingSnapshot nameless = Snapshot("../escape");
                AddEntry(nameless, "m", "p", new ModelPricing(1, 1, 1));
                await MuxAssert.ThrowsAsync<PricingProviderException>(() => context.Cache.SaveAsync(nameless, ct), "bad name").ConfigureAwait(false);
                MuxAssert.IsFalse(File.Exists(context.Cache.SnapshotPath("weathertop")), "nothing written");
                MuxAssert.Throws<ArgumentException>(() => context.Cache.SnapshotPath("../../etc/passwd"), "path traversal refused");
            });
            Add("CacheIgnoresCorruptFiles", "A corrupt, empty, wrong-format, wrong-provider, or model-less cache file loads as no snapshot", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                string path = context.Cache.SnapshotPath("weathertop");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                foreach (string bad in new[] { "{not json", string.Empty, "null", "{\"format\":99,\"provider\":\"weathertop\",\"models\":{\"m\":{\"model\":\"m\",\"pricing\":{\"inputPerMTok\":1}}}}", "{\"format\":1,\"provider\":\"other\",\"models\":{\"m\":{\"model\":\"m\",\"pricing\":{\"inputPerMTok\":1}}}}", "{\"format\":1,\"provider\":\"weathertop\",\"models\":{}}" })
                {
                    await File.WriteAllTextAsync(path, bad, ct).ConfigureAwait(false);
                    MuxAssert.IsNull(context.Cache.Load("weathertop"), "ignored: " + bad);
                }

                await File.WriteAllTextAsync(context.Cache.StatusPath("weathertop"), "{broken", ct).ConfigureAwait(false);
                MuxAssert.IsNull(context.Cache.LoadStatus("weathertop").LastAttemptUtc, "corrupt status reads as none");
            });

            // --- effective table ---
            Add("FileSourceIsUnchanged", "With the default file source the effective table is exactly pricing.json, with no snapshot and no notice", (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext();
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["claude-opus-5-5"] = new ModelPricing(4, 0.2, 20), ["my-model"] = new ModelPricing(1, 0.5, 2) });
                MuxAssert.AreEqual("file", new PricingSettings().Source, "default source");
                long before = PricingRefreshService.BackgroundStarts;
                PricingTable loaded = SettingsLoader.LoadPricing();
                PricingTable file = SettingsLoader.LoadPricingFile();
                MuxAssert.AreEqual(file.Models.Count, loaded.Models.Count, "same models");
                foreach (KeyValuePair<string, ModelPricing> entry in file.Models)
                {
                    MuxAssert.AreEqual(entry.Value.InputPerMTok, loaded.Models[entry.Key].InputPerMTok, entry.Key + " input");
                    MuxAssert.AreEqual(entry.Value.OutputPerMTok, loaded.Models[entry.Key].OutputPerMTok, entry.Key + " output");
                }

                MuxAssert.AreEqual(file.Version, loaded.Version, "version unchanged");
                EffectivePricing effective = context.Service.Effective();
                MuxAssert.IsNull(effective.Snapshot, "no snapshot");
                MuxAssert.IsFalse(effective.UsingFallback, "not a fallback");
                MuxAssert.AreEqual(0, effective.Notices.Count, "no notices");
                MuxAssert.AreEqual(PricingEntrySourceEnum.Default, effective.Sources["claude-opus-5-5"], "default entry");
                MuxAssert.AreEqual(PricingEntrySourceEnum.File, effective.Sources["my-model"], "user entry");
                MuxAssert.AreEqual(before, PricingRefreshService.BackgroundStarts, "no background refresh");
                MuxAssert.IsFalse(Directory.Exists(context.Cache.Directory), "no cache folder");
                return Task.CompletedTask;
            });
            Add("NoSnapshotFallsBackToFileWithNotice", "A provider source with nothing cached prices from pricing.json and says so", (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop("http://127.0.0.1:9");
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["my-model"] = new ModelPricing(1, 1, 1) });
                EffectivePricing effective = context.Service.Effective();
                MuxAssert.IsTrue(effective.UsingFallback, "fallback");
                MuxAssert.AreEqual(1.0, effective.Table.Models["my-model"].InputPerMTok, "file prices");
                MuxAssert.Contains("pricing.json applies", effective.Notices.Single(), "notice");
                PricingSourceStatus status = context.Service.GetStatus();
                MuxAssert.IsTrue(status.Stale, "stale without a snapshot");
                MuxAssert.IsNull(status.FetchedUtc, "never fetched");
                return Task.CompletedTask;
            });
            Add("UnknownSourceFallsBackWithNotice", "An unknown source name prices from pricing.json and names the known sources", (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.WriteSettings((PricingSettings p) => p.Source = "gone-provider");
                EffectivePricing effective = context.Service.Effective();
                MuxAssert.IsTrue(effective.UsingFallback, "fallback");
                MuxAssert.Contains("weathertop", effective.Notices.Single(), "lists known sources");
                PricingSourceStatus status = context.Service.GetStatus();
                MuxAssert.IsFalse(status.Known, "unknown");
                MuxAssert.AreEqual("gone-provider", status.DisplayName, "name shown");
                return Task.CompletedTask;
            });
            Add("SeededDefaultsYieldToProvider", "Seeded default prices are not overrides: the provider's price replaces them; models it lacks keep their default", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop("http://127.0.0.1:9");
                context.WriteSeededDefaults();
                PricingSnapshot snapshot = Snapshot("weathertop");
                AddEntry(snapshot, "claude-opus-4-8", "anthropic", new ModelPricing(5, 0.5, 25));
                await context.Cache.SaveAsync(snapshot, ct).ConfigureAwait(false);
                EffectivePricing effective = context.Service.Effective();
                MuxAssert.AreEqual(5.0, effective.Table.Models["claude-opus-4-8"].InputPerMTok, "provider replaced the stale default");
                MuxAssert.AreEqual(PricingEntrySourceEnum.Provider, effective.Sources["claude-opus-4-8"], "provider origin");
                MuxAssert.AreEqual(PricingEntrySourceEnum.Default, effective.Sources["claude-haiku-4-5"], "default kept for a model the provider lacks");
                MuxAssert.AreEqual(0, context.Service.GetStatus().OverrideCount, "no overrides");
                MuxAssert.Contains("weathertop ", effective.Table.Version, "version names the provider");
            });
            Add("OverridesWinByDefault", "A pricing.json entry that differs from the default is an override and wins over the provider", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop("http://127.0.0.1:9");
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["claude-opus-5-5"] = new ModelPricing(1, 0.1, 2) });
                await SaveOpusSnapshotAsync(context, ct).ConfigureAwait(false);
                EffectivePricing effective = context.Service.Effective();
                MuxAssert.AreEqual(1.0, effective.Table.Models["claude-opus-5-5"].InputPerMTok, "override wins");
                MuxAssert.AreEqual(PricingEntrySourceEnum.Override, effective.Sources["claude-opus-5-5"], "override origin");
                MuxAssert.IsFalse(effective.Upstreams.ContainsKey("claude-opus-5-5"), "no upstream for an override");
                MuxAssert.AreEqual(1, context.Service.GetStatus().OverrideCount, "one override");
            });
            Add("OverridesLoseWhenTurnedOff", "With overridesWin false the provider's price wins over pricing.json", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop("http://127.0.0.1:9");
                context.WriteSettings((PricingSettings p) => p.OverridesWin = false);
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["claude-opus-5-5"] = new ModelPricing(1, 0.1, 2), ["only-mine"] = new ModelPricing(7, 7, 7) });
                await SaveOpusSnapshotAsync(context, ct).ConfigureAwait(false);
                EffectivePricing effective = context.Service.Effective();
                MuxAssert.AreEqual(4.0, effective.Table.Models["claude-opus-5-5"].InputPerMTok, "provider wins");
                MuxAssert.AreEqual(PricingEntrySourceEnum.Provider, effective.Sources["claude-opus-5-5"], "provider origin");
                MuxAssert.AreEqual(7.0, effective.Table.Models["only-mine"].InputPerMTok, "an override the provider lacks still applies");
            });
            Add("AdapterPicksUpstreamPrice", "The endpoint's adapter picks that upstream's price when the snapshot has several", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext();
                context.UseWeathertop("http://127.0.0.1:9");
                await SaveOpusSnapshotAsync(context, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4.0, SettingsLoader.LoadPricing().Models["claude-opus-5-5"].InputPerMTok, "no adapter: first provider");
                MuxAssert.AreEqual(4.0, SettingsLoader.LoadPricing(AdapterTypeEnum.Anthropic).Models["claude-opus-5-5"].InputPerMTok, "anthropic");
                MuxAssert.AreEqual(4.4, SettingsLoader.LoadPricing(AdapterTypeEnum.Vertex).Models["claude-opus-5-5"].InputPerMTok, "vertex");
                MuxAssert.AreEqual(4.0, SettingsLoader.LoadPricing(AdapterTypeEnum.Ollama).Models["claude-opus-5-5"].InputPerMTok, "unmapped adapter: first provider");
                EffectivePricing vertex = context.Service.Effective("google-vertex");
                MuxAssert.AreEqual("google-vertex", vertex.Upstreams["claude-opus-5-5"], "upstream recorded");
            });
            Add("AdapterMapCoversAdapters", "Adapters map to Weathertop provider ids; local and generic adapters map to none", (CancellationToken ct) =>
            {
                MuxAssert.AreEqual("openai", PricingAdapterMap.UpstreamFor(AdapterTypeEnum.OpenAi), "openai");
                MuxAssert.AreEqual("openai", PricingAdapterMap.UpstreamFor(AdapterTypeEnum.AzureOpenAi), "azure");
                MuxAssert.AreEqual("anthropic", PricingAdapterMap.UpstreamFor(AdapterTypeEnum.Anthropic), "anthropic");
                MuxAssert.AreEqual("google", PricingAdapterMap.UpstreamFor(AdapterTypeEnum.Gemini), "gemini");
                MuxAssert.AreEqual("google-vertex", PricingAdapterMap.UpstreamFor(AdapterTypeEnum.Vertex), "vertex");
                MuxAssert.AreEqual("xai", PricingAdapterMap.UpstreamFor(AdapterTypeEnum.XAi), "xai");
                MuxAssert.IsNull(PricingAdapterMap.UpstreamFor(AdapterTypeEnum.Ollama), "ollama");
                MuxAssert.IsNull(PricingAdapterMap.UpstreamFor(null), "none");
                return Task.CompletedTask;
            });
            Add("DatedModelIdsMatch", "Dated, versioned, and path-style model ids resolve to the base id; an exact entry wins", (CancellationToken ct) =>
            {
                PricingTable table = new PricingTable();
                table.Models["claude-opus-5-5"] = new ModelPricing(4, 0.2, 20);
                table.Models["gpt-5.5"] = new ModelPricing(5, 0.5, 30);
                table.Models["gpt-5.5-2026-01-01"] = new ModelPricing(1, 1, 1);
                foreach (string id in new[] { "claude-opus-5-5-20261201", "claude-opus-5-5@20261201", "publishers/anthropic/models/claude-opus-5-5", "projects/p/locations/us/publishers/anthropic/models/claude-opus-5-5@001", "CLAUDE-OPUS-5-5" })
                {
                    MuxAssert.IsTrue(table.TryResolveKey(id, out string key) && key == "claude-opus-5-5", id + " resolves");
                }

                MuxAssert.IsTrue(table.TryResolveKey("gpt-5.5-2026-01-01", out string exact) && exact == "gpt-5.5-2026-01-01", "exact dated entry wins");
                MuxAssert.IsTrue(table.TryResolveKey("gpt-5.5-2026-02-02", out string dashed) && dashed == "gpt-5.5", "dashed date stripped");
                MuxAssert.IsFalse(table.TryResolveKey("claude-opus-5", out string _), "no prefix guessing");
                MuxAssert.IsFalse(table.TryResolveKey(null, out string _), "null");
                MuxAssert.IsTrue(table.ComputeCostUsd("claude-opus-5-5-20261201", 1000000, 0, 0) > 3.99, "cost uses the match");
                return Task.CompletedTask;
            });

            // --- settings ---
            Add("SettingsRoundTripThroughLoader", "Every pricing setting survives SettingsLoader save and load (the normalizer copies the group)", (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext();
                MuxSettings settings = SettingsLoader.LoadSettings();
                settings.Pricing.Source = "weathertop";
                settings.Pricing.RefreshHours = 6;
                settings.Pricing.OverridesWin = false;
                settings.Pricing.AutoRefresh = false;
                settings.Pricing.Weathertop.BaseUrl = "https://prices.example.test/";
                settings.Pricing.Weathertop.Providers = new List<string> { "xai", "openai" };
                settings.Pricing.Weathertop.TimeoutSeconds = 45;
                settings.Pricing.Weathertop.MaxRetryAfterSeconds = 9;
                SettingsLoader.SaveSettings(settings);
                PricingSettings loaded = SettingsLoader.LoadSettings().Pricing;
                MuxAssert.AreEqual("weathertop", loaded.Source, "source");
                MuxAssert.AreEqual(6, loaded.RefreshHours, "refresh hours");
                MuxAssert.IsFalse(loaded.OverridesWin, "overrides win");
                MuxAssert.IsFalse(loaded.AutoRefresh, "auto refresh");
                MuxAssert.AreEqual("https://prices.example.test", loaded.Weathertop.BaseUrl, "base url, trailing slash trimmed");
                MuxAssert.AreEqual("xai,openai", String.Join(",", loaded.Weathertop.Providers), "providers in order");
                MuxAssert.AreEqual(45, loaded.Weathertop.TimeoutSeconds, "timeout");
                MuxAssert.AreEqual(9, loaded.Weathertop.MaxRetryAfterSeconds, "retry cap");
                MuxAssert.Contains("\"pricing\"", File.ReadAllText(Path.Combine(context.Directory, "settings.json")), "written under pricing");
                return Task.CompletedTask;
            });
            Add("SettingsNormalizeAndClamp", "Pricing settings in settings.json are trimmed, lowercased, deduplicated, and clamped", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext();
                await File.WriteAllTextAsync(Path.Combine(context.Directory, "settings.json"), "{\"pricing\":{\"source\":\"  WeatherTop \",\"refreshHours\":0,\"weathertop\":{\"baseUrl\":\"   \",\"providers\":[\" OpenAI\",\"openai\",\"\",\"Anthropic\"],\"timeoutSeconds\":0,\"maxRetryAfterSeconds\":9999}}}", ct).ConfigureAwait(false);
                PricingSettings loaded = SettingsLoader.LoadSettings().Pricing;
                MuxAssert.AreEqual("weathertop", loaded.Source, "source normalized");
                MuxAssert.AreEqual(PricingSettings.MinRefreshHours, loaded.RefreshHours, "refresh clamped up");
                MuxAssert.AreEqual(WeathertopSettings.DefaultBaseUrl, loaded.Weathertop.BaseUrl, "blank url is the default");
                MuxAssert.AreEqual("openai,anthropic", String.Join(",", loaded.Weathertop.Providers), "providers cleaned");
                MuxAssert.AreEqual(1, loaded.Weathertop.TimeoutSeconds, "timeout clamped up");
                MuxAssert.AreEqual(120, loaded.Weathertop.MaxRetryAfterSeconds, "retry cap clamped down");
                PricingSettings direct = new PricingSettings { RefreshHours = 100000, Source = null! };
                MuxAssert.AreEqual(PricingSettings.MaxRefreshHours, direct.RefreshHours, "clamped down");
                MuxAssert.AreEqual("file", direct.Source, "null source is file");
                direct.Weathertop = null!;
                MuxAssert.IsNotNull(direct.Weathertop, "never null");
                direct.Weathertop.Providers = new List<string>();
                MuxAssert.AreEqual("openai,anthropic,google,xai,google-vertex", String.Join(",", direct.Weathertop.Providers), "empty list is the default list");
            });
            Add("MissingPricingSectionIsDefaults", "A settings.json without pricing loads the defaults (file source, behavior unchanged)", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext();
                await File.WriteAllTextAsync(Path.Combine(context.Directory, "settings.json"), "{\"maxTurns\":12}", ct).ConfigureAwait(false);
                PricingSettings loaded = SettingsLoader.LoadSettings().Pricing;
                MuxAssert.AreEqual("file", loaded.Source, "file");
                MuxAssert.AreEqual(24, loaded.RefreshHours, "24 hours");
                MuxAssert.IsTrue(loaded.OverridesWin && loaded.AutoRefresh, "defaults on");
                await File.WriteAllTextAsync(Path.Combine(context.Directory, "settings.json"), "{broken", ct).ConfigureAwait(false);
                MuxAssert.AreEqual("file", EffectivePricingService.LoadSettings(context.Directory).Source, "unreadable settings price from the file");
            });

            // --- service ---
            Add("SetSourceSavesOnlyTheSource", "Switching the source saves pricing.source and leaves every other setting alone; refresh false fetches nothing", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                SettingsStore store = new SettingsStore(context.Directory);
                MuxSettings original = store.LoadPersisted();
                original.ToolTimeoutMs = 45000;
                original.Pricing.Weathertop.BaseUrl = fake.Url;
                store.Save(original);
                PricingRefreshResult? result = await context.Service.SetSourceAsync("WeatherTop", false, ct).ConfigureAwait(false);
                MuxAssert.IsNull(result, "no refresh");
                MuxSettings saved = store.Load();
                MuxAssert.AreEqual("weathertop", saved.Pricing.Source, "source saved by its registry name");
                MuxAssert.AreEqual(45000, saved.ToolTimeoutMs, "other settings kept");
                MuxAssert.AreEqual(0, fake.Requests.Count, "nothing fetched");
                await MuxAssert.ThrowsAsync<PricingProviderException>(() => context.Service.SetSourceAsync("nope", true, ct), "unknown refused").ConfigureAwait(false);
                MuxAssert.AreEqual("weathertop", store.Load().Pricing.Source, "unchanged after refusal");
                MuxAssert.IsNull(await context.Service.SetSourceAsync("file", true, ct).ConfigureAwait(false), "file needs no refresh");
            });
            Add("DescribeExplainsOrigin", "Describe gives the matched id, price, origin, upstream, other providers' prices, and notes", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                context.UseWeathertop("http://127.0.0.1:9");
                context.WritePricingFile(new Dictionary<string, ModelPricing> { ["mine"] = new ModelPricing(2, 2, 2) });
                await SaveOpusSnapshotAsync(context, ct).ConfigureAwait(false);
                PricingModelInfo opus = context.Service.Describe("claude-opus-5-5-20261201");
                MuxAssert.AreEqual("claude-opus-5-5", opus.MatchedModel, "matched");
                MuxAssert.AreEqual("provider", opus.Origin, "origin");
                MuxAssert.AreEqual("anthropic", opus.Upstream, "upstream");
                MuxAssert.AreEqual(2, opus.ByProvider.Count, "both providers");
                MuxAssert.AreEqual("variants exist", opus.Notes.Single(), "notes");
                MuxAssert.AreEqual("override", context.Service.Describe("mine").Origin, "override");
                MuxAssert.IsNull(context.Service.Describe("ghost").Pricing, "unpriced");
                MuxAssert.Throws<ArgumentException>(() => context.Service.Describe(" "), "blank refused");
                List<PricingModelInfo> all = context.Service.DescribeAll();
                MuxAssert.AreEqual("claude-opus-5-5,mine", String.Join(",", all.Select(m => m.Model)), "sorted list of every price");
            });
            Add("EstimateNeedsCapableSource", "Estimating with the file source is refused with a message naming weathertop", async (CancellationToken ct) =>
            {
                using PricingTestContext context = new PricingTestContext(activate: false);
                NotSupportedException ex = await MuxAssert.ThrowsAsync<NotSupportedException>(() => context.Service.EstimateAsync(new List<PricingEstimateItem>(), ct), "refused").ConfigureAwait(false);
                MuxAssert.Contains("weathertop", ex.Message, "names a capable source");
            });
            Add("OverrideClassifierTolerance", "A pricing.json entry equal to the default within rounding is not an override; any real difference is", (CancellationToken ct) =>
            {
                MuxAssert.IsFalse(PricingOverrideClassifier.IsOverride("claude-opus-5-5", new ModelPricing(4.0000001, 0.2, 20)), "rounding");
                MuxAssert.IsTrue(PricingOverrideClassifier.IsOverride("claude-opus-5-5", new ModelPricing(4.01, 0.2, 20)), "changed input");
                MuxAssert.IsTrue(PricingOverrideClassifier.IsOverride("claude-opus-5-5", new ModelPricing(4, 0.2, 21)), "changed output");
                MuxAssert.IsTrue(PricingOverrideClassifier.IsOverride("not-a-default", new ModelPricing(4, 0.2, 20)), "user model");
                MuxAssert.IsTrue(PricingOverrideClassifier.IsOverride("CLAUDE-OPUS-5-5", new ModelPricing(4, 0.2, 20)) == false, "case-insensitive default");
                return Task.CompletedTask;
            });

            return new TestSuiteDescriptor(SuiteId, "Pricing providers: registry, cache, effective table, settings", cases);
        }

        #endregion

        #region Private-Methods

        private static PricingSnapshot Snapshot(string provider)
        {
            return new PricingSnapshot { Provider = provider, FetchedUtc = DateTime.UtcNow.AddMinutes(-5), SourceUrl = "https://weathertop.info" };
        }

        private static void AddEntry(PricingSnapshot snapshot, string model, string upstream, ModelPricing pricing)
        {
            PricingSnapshotEntry entry = new PricingSnapshotEntry { Model = model, Provider = upstream, Pricing = pricing };
            entry.ByProvider[upstream] = pricing;
            snapshot.Models[model] = entry;
        }

        private static Task SaveOpusSnapshotAsync(PricingTestContext context, CancellationToken ct)
        {
            PricingSnapshot snapshot = Snapshot("weathertop");
            AddEntry(snapshot, "claude-opus-5-5", "anthropic", new ModelPricing(4, 0.2, 20));
            snapshot.Models["claude-opus-5-5"].ByProvider["google-vertex"] = new ModelPricing(4.4, 0.2, 22);
            snapshot.Models["claude-opus-5-5"].Notes.Add("variants exist");
            return context.Cache.SaveAsync(snapshot, ct);
        }

        #endregion
    }
}
