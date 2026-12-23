namespace Mux.Core.Pricing
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A source of model prices. Adding a provider is one class implementing this interface plus one
    /// <see cref="PricingProviderRegistry.Register"/> call; the effective pricing table, the cache, the refresh, and every
    /// surface (CLI, terminal, REST, dashboard, desktop, VS Code) pick it up by name.
    /// <para>Thread safety: implementations must be safe for concurrent use.</para>
    /// </summary>
    public interface IPricingProvider
    {
        /// <summary>The registry name: lowercase letters, digits, and dashes, for example <c>weathertop</c>. Never null.</summary>
        string Name { get; }

        /// <summary>A display name, for example <c>Weathertop</c>. Never null.</summary>
        string DisplayName { get; }

        /// <summary>One sentence on where the prices come from. Never null.</summary>
        string Description { get; }

        /// <summary>Whether the provider fetches over the network (and so is cached and refreshed). False for <c>file</c>.</summary>
        bool IsRemote { get; }

        /// <summary>Whether <see cref="EstimateAsync"/> is supported.</summary>
        bool SupportsEstimates { get; }

        /// <summary>
        /// Fetch every price the provider has.
        /// </summary>
        /// <param name="request">The settings and configuration directory.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The prices. Never null and never empty: a provider with nothing to return throws.</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="request"/> is null.</exception>
        /// <exception cref="PricingProviderException">The prices could not be fetched or parsed.</exception>
        /// <exception cref="System.OperationCanceledException">The token was cancelled.</exception>
        Task<PricingSnapshot> FetchAsync(PricingFetchRequest request, CancellationToken token);

        /// <summary>
        /// Price usage exactly, at the rates of the day it happened, including tiers and variants the cached table cannot
        /// express.
        /// </summary>
        /// <param name="request">The settings and configuration directory.</param>
        /// <param name="items">The usage to price.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The cost. Never null.</returns>
        /// <exception cref="System.ArgumentNullException">An argument is null.</exception>
        /// <exception cref="System.NotSupportedException"><see cref="SupportsEstimates"/> is false.</exception>
        /// <exception cref="PricingProviderException">The estimate failed.</exception>
        /// <exception cref="System.OperationCanceledException">The token was cancelled.</exception>
        Task<PricingEstimateResult> EstimateAsync(PricingFetchRequest request, IReadOnlyList<PricingEstimateItem> items, CancellationToken token);
    }
}
