namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;

    /// <summary>
    /// The default pricing source: <c>pricing.json</c> in the configuration directory, with the curated defaults seeded
    /// into it. It reads a local file, so it is never cached or refreshed, and with it selected usage is priced exactly
    /// as it was before pricing providers existed.
    /// <para>Thread safety: safe for concurrent use.</para>
    /// </summary>
    public sealed class FilePricingProvider : IPricingProvider
    {
        #region Public-Members

        /// <summary>The registry name.</summary>
        public const string ProviderName = "file";

        /// <inheritdoc/>
        public string Name => ProviderName;

        /// <inheritdoc/>
        public string DisplayName => "pricing.json";

        /// <inheritdoc/>
        public string Description => "Per-model prices you keep in pricing.json, seeded with curated defaults.";

        /// <inheritdoc/>
        public bool IsRemote => false;

        /// <inheritdoc/>
        public bool SupportsEstimates => false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="FilePricingProvider"/> class.
        /// </summary>
        public FilePricingProvider()
        {
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public async Task<PricingSnapshot> FetchAsync(PricingFetchRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            PricingTable table = await new PricingStore(request.ConfigDirectory).LoadAsync(token).ConfigureAwait(false);
            PricingSnapshot snapshot = new PricingSnapshot { Provider = ProviderName, FetchedUtc = DateTime.UtcNow, SourceUrl = PricingStore.FileName };
            foreach (KeyValuePair<string, ModelPricing> entry in table.Models)
            {
                if (entry.Value == null) continue;
                PricingSnapshotEntry item = new PricingSnapshotEntry { Model = entry.Key, Provider = ProviderName, Pricing = entry.Value };
                item.ByProvider[ProviderName] = entry.Value;
                snapshot.Models[entry.Key] = item;
            }

            if (snapshot.Models.Count == 0)
            {
                throw new PricingProviderException("empty", PricingStore.FileName + " has no model prices.");
            }

            return snapshot;
        }

        /// <inheritdoc/>
        public Task<PricingEstimateResult> EstimateAsync(PricingFetchRequest request, IReadOnlyList<PricingEstimateItem> items, CancellationToken token)
        {
            throw new NotSupportedException("The file pricing source cannot price usage exactly; use a provider that supports estimates, such as weathertop.");
        }

        #endregion
    }
}
