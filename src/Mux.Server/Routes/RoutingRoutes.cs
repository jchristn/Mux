namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver;

    /// <summary>
    /// Routes for model routing (<c>routing.json</c>): read the profiles with today's spend and the spend caps, and
    /// replace them. The same file the terminal <c>/routing</c> view, the desktop editor, and every run use. Changes
    /// through the Mux Cloud relay are allowed (a remote user has the same rights as a local one).
    /// </summary>
    public sealed class RoutingRoutes
    {
        #region Private-Members

        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        private readonly Func<RoutingStore> _StoreFactory;
        private readonly Administration.ServerAdministration? _Admin;

        #endregion

        #region Constructors-and-Factories

        /// <summary>Instantiate.</summary>
        /// <param name="admin">The server's administration state; a save is recorded in its audit log. Null records none.</param>
        /// <param name="storeFactory">Creates the routing store; null uses the active configuration directory.</param>
        public RoutingRoutes(Administration.ServerAdministration? admin = null, Func<RoutingStore>? storeFactory = null)
        {
            _Admin = admin;
            _StoreFactory = storeFactory ?? (() => new RoutingStore());
        }

        #endregion

        #region Public-Methods

        /// <summary>Register routes.</summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="routes"/> is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));

            routes.Get("/v3.0/api/settings/routing", async (req) =>
            {
                RoutingStore store = _StoreFactory();
                RoutingConfig config;
                try
                {
                    config = await store.LoadAsync(req.Http.Token).ConfigureAwait(false);
                }
                catch (JsonException ex)
                {
                    req.Http.Response.StatusCode = 500;
                    return new ApiError("ConfigInvalid", ex.Message);
                }

                req.Http.Response.StatusCode = 200;
                return await BuildAsync(config, store.ConfigDirectory, req.Http.Token).ConfigureAwait(false);
            }, Documentation.SettingsApiDoc.RoutingGet);

            routes.Put("/v3.0/api/settings/routing", async (req) =>
            {
                RoutingSettingsRequest? body;
                try
                {
                    body = JsonSerializer.Deserialize<RoutingSettingsRequest>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions);
                }
                catch (JsonException)
                {
                    req.Http.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (body?.Profiles == null)
                {
                    req.Http.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "'profiles' is required (an empty list removes every profile).");
                }

                RoutingConfig config = new RoutingConfig { ActiveProfile = body.ActiveProfile, Profiles = body.Profiles };
                List<string> errors = RoutingValidator.Validate(config);
                if (errors.Count > 0)
                {
                    req.Http.Response.StatusCode = 400;
                    return new ApiError("BadRequest", "The routing configuration is not valid: " + string.Join("; ", errors));
                }

                RoutingStore store = _StoreFactory();
                try
                {
                    await store.SaveAsync(config, req.Http.Token).ConfigureAwait(false);
                    if (_Admin?.Audit != null)
                    {
                        await _Admin.Audit.RecordAsync(Administration.AuditEventTypes.SettingsUpdated, Administration.AuditRecorder.Success, req.Http, "routing", "PUT /v3.0/api/settings/routing", null, req.Http.Token).ConfigureAwait(false);
                    }

                    req.Http.Response.StatusCode = 200;
                    return await BuildAsync(store.Load(), store.ConfigDirectory, req.Http.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                {
                    req.Http.Response.StatusCode = 500;
                    return new ApiError("SaveFailed", "Could not save the routing configuration: " + ex.Message);
                }
            }, Documentation.SettingsApiDoc.RoutingPut);
        }

        #endregion

        #region Private-Methods

        private static async Task<RoutingSettingsDto> BuildAsync(RoutingConfig config, string configDirectory, System.Threading.CancellationToken token)
        {
            MuxSettings settings;
            List<string> endpointNames = new List<string>();
            try
            {
                settings = SettingsLoader.LoadSettings();
                foreach (EndpointConfig endpoint in new Mux.Core.Endpoints.EndpointStore(configDirectory).Load()) endpointNames.Add(endpoint.Name);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                settings = new MuxSettings();
            }

            double spend = await UsageDailySpendSource.FromSettings(settings, configDirectory, () => SettingsLoader.LoadPricing()).GetSpendTodayUsdAsync(token).ConfigureAwait(false);
            RoutingSettingsDto dto = new RoutingSettingsDto
            {
                ActiveProfile = config.ActiveProfile,
                Profiles = config.Clone().Profiles,
                Endpoints = endpointNames,
                CallKinds = new List<string>(RoutingCallKinds.All),
                Limits = settings.Limits.Clone(),
                SpendTodayUsd = spend,
                Warnings = RoutingValidator.Warnings(config, endpointNames)
            };

            return dto;
        }

        #endregion
    }
}
