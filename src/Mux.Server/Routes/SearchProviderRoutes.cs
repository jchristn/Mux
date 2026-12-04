namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// External web search configuration: the switches (<c>GET</c> and <c>PUT /v3.0/api/search/settings</c>) and
    /// per-record provider routes under <c>/v3.0/api/search/providers</c>, plus make-default. Provider API keys are never
    /// returned (<c>apiKeySet</c> reports whether one is stored); a blank key on write keeps the stored key.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class SearchProviderRoutes
    {
        #region Private-Members

        private static readonly List<string> _ProviderTypes = new List<string> { "tavily", "you" };

        private readonly ConfigRecordRoutes<MuxSettings, ExternalSearchProviderConfig, SearchProviderDto> _Records = new ConfigRecordRoutes<MuxSettings, ExternalSearchProviderConfig, SearchProviderDto>(
            "/v3.0/api/search/providers", "search provider",
            origin => new SearchProviderMutations(SettingsLoader.GetConfigDirectory(), origin),
            ToDto, FromDto,
            new ListPager<SearchProviderDto>().Sort("name", p => p.Name).Sort("providerType", p => p.ProviderType).Search(p => p.Name),
            Documentation.SettingsApiDoc.SearchProviderRecords);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, "/v3.0/api/search/settings", RouteOperationEnum.Read, Documentation.SettingsApiDoc.SearchGet, GetSettingsAsync);
            routes.Add(HttpMethod.PUT, "/v3.0/api/search/settings", RouteOperationEnum.Write, Documentation.SettingsApiDoc.SearchPut, PutSettingsAsync);
            _Records.Register(routes);
            routes.Add(HttpMethod.POST, "/v3.0/api/search/providers/{id}/default", RouteOperationEnum.Write, Documentation.SettingsApiDoc.SearchProviderDefault, SetDefaultAsync);
        }

        #endregion

        #region Private-Methods

        private Task GetSettingsAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, SettingsDto(SettingsLoader.LoadSettings().ExternalSearch));
        }

        // Changes only the switches; providers are written through their own routes.
        private Task PutSettingsAsync(HttpContextBase ctx)
        {
            SearchSettingsDto body = Api.ReadJson<SearchSettingsDto>(ctx);
            new SearchProviderMutations(SettingsLoader.GetConfigDirectory(), Origin(ctx)).SetOptions(body.Enabled, body.AllowFallback);
            return Api.OkAsync(ctx, SettingsDto(SettingsLoader.LoadSettings().ExternalSearch));
        }

        private Task SetDefaultAsync(HttpContextBase ctx)
        {
            SearchProviderMutations mutations = new SearchProviderMutations(SettingsLoader.GetConfigDirectory(), Origin(ctx));
            string idOrName = Api.Path(ctx, "id");
            List<ExternalSearchProviderConfig> current = mutations.Store.Load();
            ExternalSearchProviderConfig? target = current.FirstOrDefault(p => String.Equals(p.Id, idOrName, StringComparison.Ordinal))
                ?? current.FirstOrDefault(p => String.Equals(p.Name, idOrName, StringComparison.OrdinalIgnoreCase));
            if (target == null || target.Id == null) throw new ResourceNotFoundException("No search provider has the id or name '" + idOrName + "'.");
            ConfigChangeSet<List<ExternalSearchProviderConfig>> changes = mutations.SetDefault(target.Id);
            ExternalSearchProviderConfig saved = (changes.Saved ?? new List<ExternalSearchProviderConfig>()).First(p => String.Equals(p.Id, target.Id, StringComparison.Ordinal));
            return Api.OkAsync(ctx, _Records.Dto(saved));
        }

        private SearchSettingsDto SettingsDto(ExternalSearchSettings settings)
        {
            return new SearchSettingsDto
            {
                Enabled = settings.Enabled,
                AllowFallback = settings.AllowFallback,
                ProviderTypes = new List<string>(_ProviderTypes),
                Providers = settings.Providers.Select(_Records.Dto).ToList()
            };
        }

        private static SearchProviderDto ToDto(ExternalSearchProviderConfig provider)
        {
            return new SearchProviderDto
            {
                Name = provider.Name,
                ProviderType = provider.ProviderType,
                Endpoint = provider.Endpoint,
                ApiKeySet = !String.IsNullOrEmpty(provider.ApiKey),
                ApiKey = null,
                Enabled = provider.Enabled,
                IsDefault = provider.IsDefault,
                TimeoutMs = provider.TimeoutMs
            };
        }

        private static ExternalSearchProviderConfig FromDto(SearchProviderDto provider, ExternalSearchProviderConfig? stored)
        {
            string type = String.IsNullOrWhiteSpace(provider.ProviderType) ? "tavily" : provider.ProviderType.Trim().ToLowerInvariant();
            if (!_ProviderTypes.Contains(type))
            {
                throw InvalidInputException.ForField("providerType", "Invalid", "Unknown provider type '" + provider.ProviderType + "'. Use " + String.Join(" or ", _ProviderTypes) + ".");
            }

            ExternalSearchProviderConfig config = new ExternalSearchProviderConfig
            {
                Name = (provider.Name ?? string.Empty).Trim(),
                ProviderType = type,
                Endpoint = provider.Endpoint ?? string.Empty,
                ApiKey = String.IsNullOrWhiteSpace(provider.ApiKey) ? stored?.ApiKey ?? string.Empty : provider.ApiKey.Trim(),
                Enabled = provider.Enabled,
                // A provider stops being the default only when another one becomes it (POST .../default or a
                // write with isDefault true), so a replace that omits or clears the flag keeps it.
                IsDefault = provider.IsDefault || (stored?.IsDefault ?? false)
            };

            if (provider.TimeoutMs > 0) config.TimeoutMs = provider.TimeoutMs;
            return config;
        }

        private static EndpointChangeOriginEnum Origin(HttpContextBase ctx)
        {
            return Api.Context(ctx).IsRelayed ? EndpointChangeOriginEnum.Relay : EndpointChangeOriginEnum.Rest;
        }

        #endregion
    }
}
