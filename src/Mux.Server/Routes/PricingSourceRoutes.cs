namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Core.Pricing;
    using Mux.Core.Settings;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over where usage cost comes from (<c>/v3.0/api/pricing/source</c>, <c>/refresh</c>, <c>/providers</c>): read
    /// the configured pricing source and how fresh its prices are, switch it, refresh it now, and list the registered
    /// providers. Every surface (the dashboard, VS Code, Mux Cloud) goes through these, backed by
    /// <see cref="PricingService"/>.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class PricingSourceRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/pricing";

        private readonly ListPager<PricingProviderSummary> _Pager = new ListPager<PricingProviderSummary>()
            .Sort("name", p => p.Name).Sort("displayName", p => p.DisplayName)
            .Search(p => p.Name).Search(p => p.DisplayName);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException"><paramref name="routes"/> is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, Base + "/source", RouteOperationEnum.Read, Documentation.PricingApiDoc.SourceGet, GetSourceAsync);
            routes.Add(HttpMethod.PUT, Base + "/source", RouteOperationEnum.Write, Documentation.PricingApiDoc.SourcePut, PutSourceAsync);
            routes.Add(HttpMethod.POST, Base + "/refresh", RouteOperationEnum.Write, Documentation.PricingApiDoc.Refresh, RefreshAsync);
            routes.Add(HttpMethod.GET, Base + "/providers", RouteOperationEnum.Read, Documentation.PricingApiDoc.Providers, ListProvidersAsync);
        }

        #endregion

        #region Private-Methods

        private static PricingService Service()
        {
            return new PricingService(SettingsLoader.GetConfigDirectory());
        }

        private static Task GetSourceAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, Service().GetStatus());
        }

        private static async Task PutSourceAsync(HttpContextBase ctx)
        {
            PricingSourceRequest body = Api.ReadJson<PricingSourceRequest>(ctx);
            if (String.IsNullOrWhiteSpace(body.Source)) throw InvalidInputException.ForField("source", "Required", "source is required.");
            PricingService service = Service();
            if (service.Registry.Find(body.Source) == null)
            {
                throw InvalidInputException.ForField("source", "UnknownPricingSource", "No pricing provider is named '" + body.Source.Trim() + "'. Known: " + String.Join(", ", service.Registry.Names) + ".");
            }

            await service.SetSourceAsync(body.Source, body.Refresh, ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, service.GetStatus()).ConfigureAwait(false);
        }

        private static async Task RefreshAsync(HttpContextBase ctx)
        {
            PricingRefreshResult result = await Service().RefreshAsync(ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, result).ConfigureAwait(false);
        }

        private Task ListProvidersAsync(HttpContextBase ctx)
        {
            List<PricingProviderSummary> items = Service().ListProviders();
            return Api.OkAsync(ctx, _Pager.Page(ctx, items));
        }

        #endregion
    }
}
