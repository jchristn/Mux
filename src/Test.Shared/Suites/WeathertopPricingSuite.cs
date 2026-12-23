namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Pricing;
    using Mux.Core.Pricing.Weathertop;
    using Mux.Core.Telemetry;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the Weathertop pricing provider against a fake Weathertop on 127.0.0.1 that answers with
    /// responses recorded from weathertop.info: rate mapping (dimensions, decimal parsing, per scaling, cached fallback,
    /// non-token units, tiers, variants), provider preference order, unknown and fallback providers, every failure class
    /// (problem+json codes, plain HTTP errors, malformed and empty payloads, 429 with <c>Retry-After</c> in seconds and as
    /// an HTTP date, network failures, timeouts, cancellation), the privacy rule (only GETs carrying provider names), and
    /// estimates.
    /// </summary>
    public static class WeathertopPricingSuite
    {
        #region Private-Members

        private const string SuiteId = "WeathertopPricing";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the Weathertop pricing suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the Weathertop cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>();
            void Add(string id, string name, Func<CancellationToken, Task> body)
            {
                cases.Add(new TestCaseDescriptor(SuiteId, id, name, body));
            }

            // --- recorded responses ---
            Add("MapsRecordedAnthropicRates", "Recorded Anthropic rates map to USD per million tokens, cache reads to the cached rate", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "anthropic" }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4, snapshot.Models.Count, "every recorded card with token prices");
                AssertPrice(snapshot, "claude-fable-5-2", 8.0, 0.20, 40.0);
                AssertPrice(snapshot, "claude-opus-5-5", 4.0, 0.20, 20.0);
                AssertPrice(snapshot, "claude-sonnet-4-6", 3.0, 0.30, 15.0);
                MuxAssert.AreEqual("anthropic", snapshot.Models["claude-fable-5-2"].Provider, "upstream recorded");
                MuxAssert.Contains("platform.claude.com", snapshot.Models["claude-fable-5-2"].SourceUrl, "source URL kept");
                MuxAssert.AreEqual(WeathertopPricingProvider.ProviderName, snapshot.Provider, "snapshot provider");
                MuxAssert.AreEqual(fake.Url, snapshot.SourceUrl, "snapshot source");
            });
            Add("MapsEveryRecordedCardExactly", "Each recorded card's input, cache read, and output prices are parsed exactly as decimals", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                string[] providers = new[] { "anthropic", "openai", "xai" };
                PricingSnapshot snapshot = await FetchAsync(fake, providers, ct).ConfigureAwait(false);
                int checkedCards = 0;
                foreach (string provider in providers)
                {
                    using JsonDocument doc = JsonDocument.Parse(FakeWeathertopServer.Fixture("rates-" + provider + ".json"));
                    foreach (JsonElement card in doc.RootElement.GetProperty("rates").EnumerateArray())
                    {
                        string model = card.GetProperty("model").GetString()!;
                        decimal? input = Recorded(card, "input_tokens");
                        decimal? output = Recorded(card, "output_tokens");
                        decimal? cached = Recorded(card, "cache_read_tokens");
                        if (input == null && output == null) continue;
                        if (snapshot.Models[model].Provider != provider) continue;
                        ModelPricing p = snapshot.Models[model].Pricing;
                        MuxAssert.AreEqual((double)(input ?? 0m), p.InputPerMTok, model + " input");
                        MuxAssert.AreEqual((double)(output ?? 0m), p.OutputPerMTok, model + " output");
                        MuxAssert.AreEqual((double)(cached ?? input ?? 0m), p.CachedInputPerMTok, model + " cached");
                        checkedCards++;
                    }
                }

                MuxAssert.IsTrue(checkedCards >= 9, "checked " + checkedCards + " recorded cards");
            });
            Add("NonTokenDimensionsIgnored", "Tool-call and storage dimensions (per 1000 calls) never leak into token prices", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "openai" }, ct).ConfigureAwait(false);
                AssertPrice(snapshot, "gpt-5.5", 5.0, 0.50, 30.0);
                AssertPrice(snapshot, "gpt-5.4-mini", 0.75, 0.075, 4.50);
            });
            Add("InputOnlyModelPricesOutputAtZero", "An embedding model with only an input price is kept, cached defaults to input, output is 0", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "openai" }, ct).ConfigureAwait(false);
                AssertPrice(snapshot, "text-embedding-3-small", 0.02, 0.02, 0.0);
            });
            Add("TiersAndVariantsBecomeNotes", "Long-context tiers and batch or regional variants are noted, and the base price applies", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "anthropic", "openai" }, ct).ConfigureAwait(false);
                string fable = String.Join(" | ", snapshot.Models["claude-fable-5-2"].Notes);
                MuxAssert.Contains("price variant(s)", fable, "variants noted");
                MuxAssert.Contains("0.025x", fable, "upstream notes kept");
                string sol = String.Join(" | ", snapshot.Models["gpt-6-sol"].Notes);
                MuxAssert.Contains("input tokens, input_tokens costs $", sol, "tier noted with its price");
                AssertPrice(snapshot, "gpt-6-sol", 2.0, 0.20, 10.0);
            });

            // --- preference order and providers ---
            Add("FirstProviderWinsAllRecorded", "A model priced by two providers takes the first configured provider's price and records both", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                PricingSnapshot first = await FetchAsync(fake, new[] { "anthropic", "google-vertex" }, ct).ConfigureAwait(false);
                AssertPrice(first, "claude-opus-5-5", 4.0, 0.20, 20.0);
                MuxAssert.AreEqual("anthropic", first.Models["claude-opus-5-5"].Provider, "first provider");
                MuxAssert.AreEqual(4.40, first.Models["claude-opus-5-5"].ByProvider["google-vertex"].InputPerMTok, "second provider recorded");
                PricingSnapshot reversed = await FetchAsync(fake, new[] { "google-vertex", "anthropic" }, ct).ConfigureAwait(false);
                AssertPrice(reversed, "claude-opus-5-5", 4.40, 0.20, 22.0);
                MuxAssert.AreEqual("google-vertex", reversed.Models["claude-opus-5-5"].Provider, "order decides");
            });
            Add("UnknownProviderSkippedWithWarning", "An unknown_provider 404 skips that provider with a warning; the rest still load", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "nope", "anthropic" }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4, snapshot.Models.Count, "anthropic loaded");
                MuxAssert.IsTrue(snapshot.Warnings.Any(w => w.Contains("'nope'", StringComparison.Ordinal)), "warning names the provider");
            });
            Add("OnlyUnknownProvidersIsEmpty", "When every provider is unknown the fetch fails as empty rather than caching nothing", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                PricingProviderException ex = await MuxAssert.ThrowsAsync<PricingProviderException>(() => FetchAsync(fake, new[] { "nope", "zilch" }, ct), "empty").ConfigureAwait(false);
                MuxAssert.AreEqual("empty", ex.Code, "code");
            });
            Add("FallbackProvidersFlagged", "Providers Weathertop serves from fallback data are flagged, with their warnings", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set("GET /v1/providers", FakeWeathertopReply.Json("{\"providers\":[{\"id\":\"anthropic\",\"name\":\"Anthropic\",\"models\":4,\"fallback\":true,\"warnings\":[\"official page unreachable\"]},{\"id\":\"devin\",\"fallback\":true,\"warnings\":[]}]}"));
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "anthropic" }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(1, snapshot.FallbackProviders.Count, "only configured providers are flagged");
                MuxAssert.AreEqual("anthropic", snapshot.FallbackProviders[0], "anthropic flagged");
                MuxAssert.IsTrue(snapshot.Warnings.Contains("anthropic: official page unreachable"), "warning kept");
            });
            Add("ProviderListFailureIsOnlyAWarning", "A failing provider list adds a warning; the rates still decide success", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set("GET /v1/providers", FakeWeathertopReply.Problem(503, "not_ready", "warming up"));
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "anthropic" }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4, snapshot.Models.Count, "rates loaded");
                MuxAssert.IsTrue(snapshot.Warnings.Any(w => w.Contains("provider list", StringComparison.Ordinal)), "warning");
            });

            // --- privacy ---
            Add("SendsOnlyGetsWithProviderNames", "A refresh sends only GETs with no body, whose only query is a provider name, as mux", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                await FetchAsync(fake, new[] { "anthropic", "openai" }, ct).ConfigureAwait(false);
                IReadOnlyList<FakeWeathertopRequest> requests = fake.Requests;
                MuxAssert.AreEqual(3, requests.Count, "providers plus one rates call per provider");
                foreach (FakeWeathertopRequest request in requests)
                {
                    MuxAssert.AreEqual("GET", request.Method, "method");
                    MuxAssert.AreEqual(string.Empty, request.Body, "no body");
                    MuxAssert.IsTrue(request.Query.Length == 0 || request.Query.StartsWith("provider=", StringComparison.Ordinal) && !request.Query.Contains('&'), "only a provider name: " + request.Query);
                    MuxAssert.Contains("mux/", request.UserAgent, "user agent");
                    MuxAssert.Contains("application/json", request.Accept, "accept");
                }

                MuxAssert.AreEqual(1, fake.Count(FakeWeathertopServer.RatesKey("anthropic")), "anthropic once");
                MuxAssert.AreEqual(1, fake.Count(FakeWeathertopServer.RatesKey("openai")), "openai once");
            });

            // --- failures ---
            Add("RatesWithoutListAreMalformed", "A 200 whose body has no rates list fails as malformed", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json("{\"as_of\":\"2026-12-22\"}"));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
            });
            Add("InvalidJsonIsMalformed", "A 200 with invalid JSON fails as malformed", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json("{\"rates\":[{\"model\":"));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
            });
            Add("EmptyAndNullBodiesAreMalformed", "A 200 with an empty body or JSON null fails as malformed", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json(string.Empty));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json("null"));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
            });
            Add("WrongTypesAreMalformed", "A price that is not a decimal string, or per that is not a number, fails as malformed", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json(Card("m", "input_tokens", "tokens", "1000000", "\"cheap\"")));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json(Card("m", "input_tokens", "tokens", "\"lots\"", "\"1\"")));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json(Card("m", "input_tokens", "tokens", "0", "\"1\"")));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Json(Card("m", "input_tokens", "tokens", "1000000", "\"-1\"")));
                await ExpectCodeAsync(fake, "malformed", ct).ConfigureAwait(false);
            });
            foreach (string[] problem in new[] { new[] { "422", "invalid_request" }, new[] { "503", "not_ready" }, new[] { "500", "internal_error" }, new[] { "404", "not_found" }, new[] { "400", "too_many_items" } })
            {
                string status = problem[0];
                string code = problem[1];
                Add("ProblemCode_" + code, "A " + status + " problem+json with code " + code + " fails the fetch with that code and status", async (CancellationToken ct) =>
                {
                    using FakeWeathertopServer fake = new FakeWeathertopServer();
                    fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.Problem(Int32.Parse(status, CultureInfo.InvariantCulture), code, "scripted"));
                    PricingProviderException ex = await ExpectCodeAsync(fake, code, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(Int32.Parse(status, CultureInfo.InvariantCulture), ex.StatusCode ?? 0, "status kept");
                    MuxAssert.Contains("scripted", ex.Message, "detail kept");
                });
            }

            Add("RecordedUnknownProviderBodyParses", "The recorded 404 unknown_provider body is understood (skip with warning)", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set(FakeWeathertopServer.RatesKey("nope"), new FakeWeathertopReply { Status = 404, ContentType = "application/problem+json", Body = FakeWeathertopServer.Fixture("problem.json") });
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "nope", "xai" }, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(snapshot.Warnings.Any(w => w.Contains("known: openai", StringComparison.Ordinal)), "recorded detail kept");
            });
            Add("PlainHttpErrorIsHttpError", "A non-2xx answer without a problem body fails as http_error with the status", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), new FakeWeathertopReply { Status = 502, ContentType = "text/html", Body = "<html>bad gateway</html>" });
                PricingProviderException ex = await ExpectCodeAsync(fake, "http_error", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(502, ex.StatusCode ?? 0, "status");
            });
            Add("RateLimitRetriesAfterSeconds", "A 429 with Retry-After seconds waits that long, retries, and succeeds", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Enqueue(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.RateLimited("2"));
                List<TimeSpan> waits = new List<TimeSpan>();
                PricingSnapshot snapshot = await FetchAsync(fake, new[] { "anthropic" }, ct, waits).ConfigureAwait(false);
                MuxAssert.AreEqual(4, snapshot.Models.Count, "succeeded after the retry");
                MuxAssert.AreEqual(1, waits.Count, "one wait");
                MuxAssert.AreEqual(TimeSpan.FromSeconds(2), waits[0], "waited Retry-After");
                MuxAssert.AreEqual(2, fake.Count(FakeWeathertopServer.RatesKey("anthropic")), "retried once");
            });
            Add("RateLimitRetriesAfterHttpDate", "A 429 with an HTTP-date Retry-After waits until that time", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                string date = DateTime.UtcNow.AddSeconds(2).ToString("R", CultureInfo.InvariantCulture);
                fake.Enqueue(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.RateLimited(date));
                List<TimeSpan> waits = new List<TimeSpan>();
                await FetchAsync(fake, new[] { "anthropic" }, ct, waits).ConfigureAwait(false);
                MuxAssert.AreEqual(1, waits.Count, "one wait");
                MuxAssert.IsTrue(waits[0] > TimeSpan.Zero && waits[0] <= TimeSpan.FromSeconds(2), "waited until the date: " + waits[0]);
            });
            Add("RateLimitWithoutHeaderWaitsOneSecond", "A 429 without Retry-After waits one second before retrying", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Enqueue(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.RateLimited(null));
                List<TimeSpan> waits = new List<TimeSpan>();
                await FetchAsync(fake, new[] { "anthropic" }, ct, waits).ConfigureAwait(false);
                MuxAssert.AreEqual(TimeSpan.FromSeconds(1), waits.Single(), "default wait");
            });
            Add("RateLimitOverCapFailsWithoutWaiting", "A Retry-After longer than maxRetryAfterSeconds fails as rate_limited without waiting", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Enqueue(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.RateLimited("3600"));
                List<TimeSpan> waits = new List<TimeSpan>();
                PricingProviderException ex = await MuxAssert.ThrowsAsync<PricingProviderException>(() => FetchAsync(fake, new[] { "anthropic" }, ct, waits), "rate limited").ConfigureAwait(false);
                MuxAssert.AreEqual("rate_limited", ex.Code, "code");
                MuxAssert.AreEqual(429, ex.StatusCode ?? 0, "status");
                MuxAssert.AreEqual(0, waits.Count, "no wait");
                MuxAssert.Contains("3600", ex.Message, "says how long");
            });
            Add("RateLimitGivesUpAfterMaxAttempts", "Repeated 429s stop after three attempts with rate_limited", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), FakeWeathertopReply.RateLimited("1"));
                List<TimeSpan> waits = new List<TimeSpan>();
                PricingProviderException ex = await MuxAssert.ThrowsAsync<PricingProviderException>(() => FetchAsync(fake, new[] { "anthropic" }, ct, waits), "gives up").ConfigureAwait(false);
                MuxAssert.AreEqual("rate_limited", ex.Code, "code");
                MuxAssert.AreEqual(3, fake.Count(FakeWeathertopServer.RatesKey("anthropic")), "three attempts");
                MuxAssert.AreEqual(2, waits.Count, "waited between attempts");
            });
            Add("UnreachableServerIsNetwork", "A closed port fails as network", async (CancellationToken ct) =>
            {
                string url;
                using (FakeWeathertopServer fake = new FakeWeathertopServer())
                {
                    url = fake.Url;
                }

                PricingSettings settings = Settings(url, new[] { "anthropic" });
                PricingProviderException ex = await MuxAssert.ThrowsAsync<PricingProviderException>(() => new WeathertopPricingProvider().FetchAsync(new PricingFetchRequest(settings, System.IO.Path.GetTempPath()), ct), "network").ConfigureAwait(false);
                MuxAssert.AreEqual("network", ex.Code, "code");
                MuxAssert.Contains("127.0.0.1", ex.Message, "names the URL");
            });
            Add("SlowServerIsTimeout", "A server slower than timeoutSeconds fails as timeout", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                FakeWeathertopReply slow = FakeWeathertopReply.Json(FakeWeathertopServer.Fixture("rates-anthropic.json"));
                slow.Delay = TimeSpan.FromSeconds(4);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), slow);
                PricingSettings settings = Settings(fake.Url, new[] { "anthropic" });
                settings.Weathertop.TimeoutSeconds = 1;
                PricingProviderException ex = await MuxAssert.ThrowsAsync<PricingProviderException>(() => new WeathertopPricingProvider().FetchAsync(new PricingFetchRequest(settings, System.IO.Path.GetTempPath()), ct), "timeout").ConfigureAwait(false);
                MuxAssert.AreEqual("timeout", ex.Code, "code");
            });
            Add("CallerCancellationIsNotTimeout", "Cancelling the caller's token surfaces as cancellation, not a provider error", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                FakeWeathertopReply slow = FakeWeathertopReply.Json(FakeWeathertopServer.Fixture("rates-anthropic.json"));
                slow.Delay = TimeSpan.FromSeconds(4);
                fake.Set(FakeWeathertopServer.RatesKey("anthropic"), slow);
                using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromMilliseconds(300));
                bool cancelled = false;
                try
                {
                    await FetchAsync(fake, new[] { "anthropic" }, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }

                MuxAssert.IsTrue(cancelled, "cancelled");
            });

            // --- parsing ---
            Add("PerMillionScalesAndParsesDecimals", "Prices parse as invariant decimals (exponents, many places) and scale by per", (CancellationToken ct) =>
            {
                MuxAssert.AreEqual(0.2m, WeathertopRateMapper.PerMillion("0.20", 1000000, "x"), "plain");
                MuxAssert.AreEqual(0.1m, WeathertopRateMapper.PerMillion("1e-1", 1000000, "x"), "exponent");
                MuxAssert.AreEqual(2500m, WeathertopRateMapper.PerMillion("2.50", 1000, "x"), "per thousand");
                MuxAssert.AreEqual(3m, WeathertopRateMapper.PerMillion("0.000003", 1, "x"), "per token");
                MuxAssert.AreEqual(0.123456789m, WeathertopRateMapper.PerMillion(" 0.123456789 ", 1000000, "x"), "exact, trimmed");
                MuxAssert.AreEqual(0m, WeathertopRateMapper.PerMillion("0", 1000000, "x"), "free");
                return Task.CompletedTask;
            });
            Add("PerMillionRejectsBadValues", "Negative, blank, comma, thousands-separated, out-of-range prices, and per of 0 are malformed", (CancellationToken ct) =>
            {
                foreach (string bad in new[] { "-1", "", "   ", "1,5", "1,000.00", "abc", "NaN", "Infinity", "$5" })
                {
                    PricingProviderException ex = MuxAssert.Throws<PricingProviderException>(() => WeathertopRateMapper.PerMillion(bad, 1000000, "x"), "rejects '" + bad + "'");
                    MuxAssert.AreEqual("malformed", ex.Code, "code for '" + bad + "'");
                }

                MuxAssert.AreEqual("malformed", MuxAssert.Throws<PricingProviderException>(() => WeathertopRateMapper.PerMillion("1", 0, "x"), "per 0").Code, "per 0");
                MuxAssert.AreEqual("malformed", MuxAssert.Throws<PricingProviderException>(() => WeathertopRateMapper.PerMillion("1", -5, "x"), "per negative").Code, "per negative");
                MuxAssert.AreEqual("malformed", MuxAssert.Throws<PricingProviderException>(() => WeathertopRateMapper.PerMillion("79228162514264337593543950335", 1, "x"), "overflow").Code, "overflow");
                return Task.CompletedTask;
            });
            Add("ParsingIgnoresCurrentCulture", "Prices parse the same under a comma-decimal culture", (CancellationToken ct) =>
            {
                CultureInfo original = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                    MuxAssert.AreEqual(0.2m, WeathertopRateMapper.PerMillion("0.20", 1000000, "x"), "dot is the decimal point");
                    MuxAssert.Throws<PricingProviderException>(() => WeathertopRateMapper.PerMillion("0,20", 1000000, "x"), "comma is not");
                }
                finally
                {
                    CultureInfo.CurrentCulture = original;
                }

                return Task.CompletedTask;
            });
            Add("MapperUnitsAndMissingPrices", "A token dimension in another unit is noted and not applied; a card with neither input nor output is skipped", (CancellationToken ct) =>
            {
                WeathertopVersion version = new WeathertopVersion();
                WeathertopRateCard card = new WeathertopRateCard { Model = "m", Version = version };
                version.Prices = new List<WeathertopPriceComponent>
                {
                    new WeathertopPriceComponent { Dimension = "input_tokens", Unit = "characters", Per = 1000, Price = "1" },
                    new WeathertopPriceComponent { Dimension = "output_tokens", Unit = "tokens", Per = 1000000, Price = "2" },
                    new WeathertopPriceComponent { Dimension = "images", Unit = "images", Per = 1, Price = "0.04" }
                };
                ModelPricing? mapped = WeathertopRateMapper.Map(card, out List<string> notes);
                MuxAssert.IsNotNull(mapped, "output alone prices the model");
                MuxAssert.AreEqual(0.0, mapped!.InputPerMTok, "input not applied");
                MuxAssert.AreEqual(2.0, mapped.OutputPerMTok, "output");
                MuxAssert.IsTrue(notes.Any(n => n.Contains("characters", StringComparison.Ordinal)), "unit noted");
                WeathertopVersion noneVersion = new WeathertopVersion();
                WeathertopRateCard none = new WeathertopRateCard { Model = "n", Version = noneVersion };
                noneVersion.Prices = new List<WeathertopPriceComponent> { new WeathertopPriceComponent { Dimension = "web_searches", Unit = "tool_calls", Per = 1000, Price = "10" } };
                MuxAssert.IsNull(WeathertopRateMapper.Map(none, out List<string> _), "no token prices");
                MuxAssert.IsNull(WeathertopRateMapper.Map(new WeathertopRateCard { Model = "v" }, out List<string> _), "no version");
                return Task.CompletedTask;
            });
            Add("ParseRetryAfterForms", "Retry-After parses seconds (capped at a day), HTTP dates (past is zero), and rejects junk", (CancellationToken ct) =>
            {
                DateTime now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
                MuxAssert.AreEqual(TimeSpan.FromSeconds(5), WeathertopClient.ParseRetryAfter("5", now), "seconds");
                MuxAssert.AreEqual(TimeSpan.FromSeconds(7), WeathertopClient.ParseRetryAfter(" 7 ", now), "trimmed");
                MuxAssert.AreEqual(TimeSpan.FromSeconds(86400), WeathertopClient.ParseRetryAfter("999999999", now), "capped");
                MuxAssert.AreEqual(TimeSpan.FromSeconds(30), WeathertopClient.ParseRetryAfter("Tue, 22 Dec 2026 12:00:30 GMT", now), "date");
                MuxAssert.AreEqual(TimeSpan.Zero, WeathertopClient.ParseRetryAfter("Tue, 22 Dec 2026 11:00:00 GMT", now), "past date");
                MuxAssert.IsNull(WeathertopClient.ParseRetryAfter(null, now), "null");
                MuxAssert.IsNull(WeathertopClient.ParseRetryAfter("soon", now), "junk");
                MuxAssert.IsNull(WeathertopClient.ParseRetryAfter("-3", now), "negative");
                return Task.CompletedTask;
            });

            // --- estimates ---
            Add("EstimatePostsUsageAndParsesDecimals", "An estimate posts usage (never prompts) and reads decimal totals, unpriced dimensions, and item errors", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set("POST /v1/estimates", FakeWeathertopReply.Json("{\"items\":[{\"id\":\"1\",\"matched_model\":\"claude-opus-5-5\",\"total\":\"0.0123456789\",\"unpriced\":[\"web_searches\"],\"warnings\":[\"tier applied\"]},{\"id\":\"2\",\"error\":{\"code\":\"unknown_model\",\"detail\":\"no such model\"}}],\"total\":\"0.0123456789\",\"errors\":1}"));
                PricingSettings settings = Settings(fake.Url, new[] { "anthropic" });
                List<PricingEstimateItem> items = new List<PricingEstimateItem>
                {
                    new PricingEstimateItem { Id = "1", Provider = "anthropic", Model = "claude-opus-5-5", InputTokens = 1000, CacheReadTokens = 200, OutputTokens = 300, TimestampUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) },
                    new PricingEstimateItem { Id = "2", Provider = "anthropic", Model = "ghost", InputTokens = 1, OutputTokens = 1 }
                };
                PricingEstimateResult result = await new WeathertopPricingProvider().EstimateAsync(new PricingFetchRequest(settings, System.IO.Path.GetTempPath()), items, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(0.0123456789m, result.TotalUsd, "total exact");
                MuxAssert.AreEqual(2, result.Items.Count, "items");
                MuxAssert.AreEqual("claude-opus-5-5", result.Items[0].MatchedModel, "matched");
                MuxAssert.AreEqual("web_searches", result.Items[0].Unpriced.Single(), "unpriced");
                MuxAssert.Contains("unknown_model", result.Items[1].Error, "item error");
                FakeWeathertopRequest posted = fake.Requests.Single(r => r.Method == "POST");
                using JsonDocument body = JsonDocument.Parse(posted.Body);
                JsonElement first = body.RootElement.GetProperty("items")[0];
                MuxAssert.AreEqual("claude-opus-5-5", first.GetProperty("model").GetString(), "model sent");
                MuxAssert.AreEqual(1000, first.GetProperty("usage").GetProperty("input_tokens").GetInt32(), "input sent");
                MuxAssert.AreEqual(200, first.GetProperty("usage").GetProperty("cache_read_tokens").GetInt32(), "cache read sent");
                MuxAssert.AreEqual("2026-12-01T00:00:00Z", first.GetProperty("timestamp").GetString(), "timestamp sent");
                MuxAssert.DoesNotContain("prompt", posted.Body, "no prompt text");
            });
            Add("EstimateMalformedTotalFails", "An estimate whose total is not a decimal string fails as malformed", async (CancellationToken ct) =>
            {
                using FakeWeathertopServer fake = new FakeWeathertopServer();
                fake.Set("POST /v1/estimates", FakeWeathertopReply.Json("{\"items\":[],\"total\":\"a lot\",\"errors\":0}"));
                PricingSettings settings = Settings(fake.Url, new[] { "anthropic" });
                PricingProviderException ex = await MuxAssert.ThrowsAsync<PricingProviderException>(() => new WeathertopPricingProvider().EstimateAsync(new PricingFetchRequest(settings, System.IO.Path.GetTempPath()), new List<PricingEstimateItem>(), ct), "malformed").ConfigureAwait(false);
                MuxAssert.AreEqual("malformed", ex.Code, "code");
            });

            return new TestSuiteDescriptor(SuiteId, "Weathertop pricing provider against a fake Weathertop", cases);
        }

        #endregion

        #region Private-Methods

        private static PricingSettings Settings(string url, IEnumerable<string> providers)
        {
            PricingSettings settings = new PricingSettings { Source = WeathertopPricingProvider.ProviderName };
            settings.Weathertop.BaseUrl = url;
            settings.Weathertop.Providers = new List<string>(providers);
            settings.Weathertop.TimeoutSeconds = 5;
            settings.Weathertop.MaxRetryAfterSeconds = 10;
            return settings;
        }

        private static Task<PricingSnapshot> FetchAsync(FakeWeathertopServer fake, IEnumerable<string> providers, CancellationToken ct, List<TimeSpan>? waits = null)
        {
            List<TimeSpan> recorded = waits ?? new List<TimeSpan>();
            WeathertopPricingProvider provider = new WeathertopPricingProvider(null, (TimeSpan wait, CancellationToken token) =>
            {
                lock (recorded) recorded.Add(wait);
                return Task.CompletedTask;
            });
            return provider.FetchAsync(new PricingFetchRequest(Settings(fake.Url, providers), System.IO.Path.GetTempPath()), ct);
        }

        private static async Task<PricingProviderException> ExpectCodeAsync(FakeWeathertopServer fake, string code, CancellationToken ct)
        {
            PricingProviderException ex = await MuxAssert.ThrowsAsync<PricingProviderException>(() => FetchAsync(fake, new[] { "anthropic" }, ct), code).ConfigureAwait(false);
            MuxAssert.AreEqual(code, ex.Code, "code");
            return ex;
        }

        private static void AssertPrice(PricingSnapshot snapshot, string model, double input, double cached, double output)
        {
            MuxAssert.IsTrue(snapshot.Models.ContainsKey(model), model + " priced");
            ModelPricing p = snapshot.Models[model].Pricing;
            MuxAssert.AreEqual(input, p.InputPerMTok, model + " input");
            MuxAssert.AreEqual(cached, p.CachedInputPerMTok, model + " cached");
            MuxAssert.AreEqual(output, p.OutputPerMTok, model + " output");
        }

        private static decimal? Recorded(JsonElement card, string dimension)
        {
            foreach (JsonElement price in card.GetProperty("version").GetProperty("prices").EnumerateArray())
            {
                if (price.GetProperty("dimension").GetString() != dimension) continue;
                if (price.GetProperty("unit").GetString() != "tokens") return null;
                return Decimal.Parse(price.GetProperty("price").GetString()!, CultureInfo.InvariantCulture) * 1000000m / price.GetProperty("per").GetInt64();
            }

            return null;
        }

        private static string Card(string model, string dimension, string unit, string perJson, string priceJson)
        {
            return "{\"as_of\":\"2026-12-22\",\"rates\":[{\"provider\":\"anthropic\",\"model\":\"" + model + "\",\"version\":{\"status\":\"current\",\"prices\":[{\"dimension\":\"" + dimension + "\",\"unit\":\"" + unit + "\",\"per\":" + perJson + ",\"price\":" + priceJson + ",\"tiers\":[]}],\"variants\":[]}}]}";
        }

        #endregion
    }
}
