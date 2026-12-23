namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Pricing.Weathertop;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Live list prices from Weathertop (https://weathertop.info), a free, keyless JSON API that reads each AI provider's
    /// official pricing page every hour (open source under Apache-2.0, and self-hostable). A fetch reads
    /// <c>GET /v1/rates?provider=&lt;p&gt;</c> for each configured provider, in preference order, and sends only provider
    /// names: never prompts or usage. A provider id Weathertop does not know is skipped with a warning; any other failure
    /// fails the whole fetch, so a partial answer never replaces a complete cached snapshot.
    /// <para>Thread safety: safe for concurrent use.</para>
    /// </summary>
    public sealed class WeathertopPricingProvider : IPricingProvider
    {
        #region Private-Members

        private readonly HttpClient? _Http;
        private readonly Func<TimeSpan, CancellationToken, Task>? _Delay;

        #endregion

        #region Public-Members

        /// <summary>The registry name.</summary>
        public const string ProviderName = "weathertop";

        /// <inheritdoc/>
        public string Name => ProviderName;

        /// <inheritdoc/>
        public string DisplayName => "Weathertop";

        /// <inheritdoc/>
        public string Description => "Live list prices read hourly from each AI provider's official pricing page (https://weathertop.info).";

        /// <inheritdoc/>
        public bool IsRemote => true;

        /// <inheritdoc/>
        public bool SupportsEstimates => true;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopPricingProvider"/> class.
        /// </summary>
        /// <param name="http">The HTTP client, or null for a shared one.</param>
        /// <param name="delay">How to wait before retrying a <c>429</c>, or null for a real delay.</param>
        public WeathertopPricingProvider(HttpClient? http = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
        {
            _Http = http;
            _Delay = delay;
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public async Task<PricingSnapshot> FetchAsync(PricingFetchRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            WeathertopSettings settings = request.Settings.Weathertop;
            WeathertopClient client = Client(settings);
            PricingSnapshot snapshot = new PricingSnapshot
            {
                Provider = ProviderName,
                FetchedUtc = DateTime.UtcNow,
                SourceUrl = settings.BaseUrl
            };

            await ReadFallbacksAsync(client, settings, snapshot, token).ConfigureAwait(false);

            foreach (string provider in settings.Providers)
            {
                WeathertopRateCardList list;
                try
                {
                    list = await client.GetAsync<WeathertopRateCardList>("/v1/rates?provider=" + Uri.EscapeDataString(provider), token).ConfigureAwait(false);
                }
                catch (PricingProviderException ex) when (ex.Code == "unknown_provider")
                {
                    snapshot.Warnings.Add("Weathertop does not know the provider '" + provider + "'; it was skipped. " + ex.Message);
                    continue;
                }

                if (list.Rates == null)
                {
                    throw new PricingProviderException("malformed", "Weathertop's rates for '" + provider + "' have no 'rates' list.");
                }

                foreach (WeathertopRateCard card in list.Rates)
                {
                    if (card == null || String.IsNullOrWhiteSpace(card.Model)) continue;
                    ModelPricing? pricing = WeathertopRateMapper.Map(card, out List<string> notes);
                    if (pricing == null) continue;
                    Add(snapshot, provider, card, pricing, notes);
                }
            }

            if (snapshot.Models.Count == 0)
            {
                throw new PricingProviderException("empty", "Weathertop returned no token prices for " + String.Join(", ", settings.Providers) + ".");
            }

            return snapshot;
        }

        /// <inheritdoc/>
        public async Task<PricingEstimateResult> EstimateAsync(PricingFetchRequest request, IReadOnlyList<PricingEstimateItem> items, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (items == null) throw new ArgumentNullException(nameof(items));
            WeathertopEstimateRequest body = new WeathertopEstimateRequest();
            foreach (PricingEstimateItem item in items)
            {
                if (item == null) continue;
                WeathertopEstimateItemIn wire = new WeathertopEstimateItemIn
                {
                    Id = item.Id,
                    Provider = item.Provider,
                    Model = item.Model,
                    Timestamp = item.TimestampUtc?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                };
                wire.Usage[WeathertopRateMapper.InputDimension] = item.InputTokens;
                if (item.CacheReadTokens > 0) wire.Usage[WeathertopRateMapper.CacheReadDimension] = item.CacheReadTokens;
                if (item.CacheWriteTokens > 0) wire.Usage["cache_write_tokens"] = item.CacheWriteTokens;
                wire.Usage[WeathertopRateMapper.OutputDimension] = item.OutputTokens;
                body.Items.Add(wire);
            }

            WeathertopEstimateResponse response = await Client(request.Settings.Weathertop).PostAsync<WeathertopEstimateRequest, WeathertopEstimateResponse>("/v1/estimates", body, token).ConfigureAwait(false);
            PricingEstimateResult result = new PricingEstimateResult { Provider = ProviderName, TotalUsd = Money(response.Total, "total") ?? 0m };
            foreach (WeathertopEstimateItemOut wire in response.Items ?? new List<WeathertopEstimateItemOut>())
            {
                if (wire == null) continue;
                result.Items.Add(new PricingEstimateItemResult
                {
                    Id = wire.Id,
                    MatchedModel = wire.MatchedModel,
                    TotalUsd = Money(wire.Total, "item total"),
                    Unpriced = wire.Unpriced ?? new List<string>(),
                    Warnings = wire.Warnings ?? new List<string>(),
                    Error = wire.Error == null ? null : (wire.Error.Code + ": " + wire.Error.Detail)
                });
            }

            return result;
        }

        #endregion

        #region Private-Methods

        private WeathertopClient Client(WeathertopSettings settings)
        {
            WeathertopClient client = new WeathertopClient(settings, _Http);
            if (_Delay != null) client.Delay = _Delay;
            return client;
        }

        private static async Task ReadFallbacksAsync(WeathertopClient client, WeathertopSettings settings, PricingSnapshot snapshot, CancellationToken token)
        {
            try
            {
                WeathertopProviderList providers = await client.GetAsync<WeathertopProviderList>("/v1/providers", token).ConfigureAwait(false);
                foreach (WeathertopProviderInfo info in providers.Providers ?? new List<WeathertopProviderInfo>())
                {
                    if (info == null || String.IsNullOrWhiteSpace(info.Id)) continue;
                    if (!settings.Providers.Contains(info.Id, StringComparer.OrdinalIgnoreCase)) continue;
                    if (info.Fallback) snapshot.FallbackProviders.Add(info.Id);
                    foreach (string warning in info.Warnings ?? new List<string>())
                    {
                        if (!String.IsNullOrWhiteSpace(warning)) snapshot.Warnings.Add(info.Id + ": " + warning);
                    }
                }
            }
            catch (PricingProviderException ex)
            {
                // The provider list only marks fallback data; the rates themselves decide success.
                snapshot.Warnings.Add("Could not read Weathertop's provider list: " + ex.Message);
            }
        }

        private static void Add(PricingSnapshot snapshot, string provider, WeathertopRateCard card, ModelPricing pricing, List<string> notes)
        {
            string model = card.Model!.Trim();
            if (!snapshot.Models.TryGetValue(model, out PricingSnapshotEntry? entry))
            {
                entry = new PricingSnapshotEntry
                {
                    Model = model,
                    Provider = provider,
                    Pricing = pricing,
                    SourceUrl = card.SourceUrl,
                    EffectiveFrom = card.Version?.EffectiveFrom
                };
                entry.Notes.AddRange(notes);
                foreach (string note in card.Notes ?? new List<string>())
                {
                    if (!String.IsNullOrWhiteSpace(note)) entry.Notes.Add(note);
                }

                snapshot.Models[model] = entry;
            }

            if (!entry.ByProvider.ContainsKey(provider)) entry.ByProvider[provider] = pricing;
        }

        private static decimal? Money(string? value, string what)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            if (!Decimal.TryParse(value.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out decimal parsed))
            {
                throw new PricingProviderException("malformed", "Weathertop sent the " + what + " '" + value + "'; expected a decimal string.");
            }

            return parsed;
        }

        #endregion
    }
}
