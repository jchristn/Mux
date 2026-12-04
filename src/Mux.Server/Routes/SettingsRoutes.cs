namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver;

    /// <summary>
    /// Read and edit the editable subset of mux settings. Secrets are masked on read; the REST API key is
    /// only changed when a caller supplies a new value.
    /// </summary>
    public sealed class SettingsRoutes
    {
        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly string? _ApiKey;
        private readonly Administration.ServerAdministration? _Admin;

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        /// <param name="admin">The server's administration state; a save is recorded in its audit log. Null records none.</param>
        public SettingsRoutes(string? apiKey, Administration.ServerAdministration? admin = null)
        {
            _ApiKey = apiKey;
            _Admin = admin;
        }

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));

            routes.Get("/v3.0/api/settings", async (req) =>
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(SettingsDto.FromSettings(settings)).ConfigureAwait(false);
            }, Documentation.SettingsApiDoc.Get);

            routes.Put("/v3.0/api/settings", async (req) =>
            {
                // A partial body changes only the fields it names: it is merged onto the current settings before the
                // DTO is applied, so a client that sends a subset never resets the rest to defaults.
                SettingsDto? dto;
                try
                {
                    string body = req.Http.Request.DataAsString ?? string.Empty;
                    dto = MergeOntoCurrent(body);
                }
                catch (Exception)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "Request body is not valid JSON.");
                }

                if (dto == null)
                {
                    req.Http.Response.StatusCode = 400;
                    return (object)new ApiError("BadRequest", "A settings object is required.");
                }

                try
                {
                    MuxSettings settings = SettingsLoader.LoadSettings();
                    dto.ApplyTo(settings);
                    SettingsLoader.SaveSettings(settings);

                    // The connect switch is credential-adjacent and written only through UpdateCloud (SaveSettings
                    // preserves the on-disk value so stale copies cannot flip it).
                    if (dto.Cloud != null)
                    {
                        bool enabled = dto.Cloud.Enabled;
                        settings.Cloud.Enabled = SettingsLoader.UpdateCloud(c => c.Enabled = enabled).Enabled;
                    }

                    if (_Admin?.Audit != null)
                    {
                        await _Admin.Audit.RecordAsync(Administration.AuditEventTypes.SettingsUpdated, Administration.AuditRecorder.Success, req.Http, "settings", "PUT /v3.0/api/settings", null, req.Http.Token).ConfigureAwait(false);
                        if (!String.IsNullOrWhiteSpace(dto.Rest?.ApiKey)) await _Admin.Audit.RecordAsync(Administration.AuditEventTypes.KeyChanged, Administration.AuditRecorder.Success, req.Http, "rest.apiKey", null, null, req.Http.Token).ConfigureAwait(false);
                    }

                    req.Http.Response.StatusCode = 200;
                    return SettingsDto.FromSettings(settings);
                }
                catch (Exception ex)
                {
                    req.Http.Response.StatusCode = 500;
                    return (object)new ApiError("SaveFailed", "Failed to save settings: " + ex.Message);
                }
            }, Documentation.SettingsApiDoc.Put);
        }

        /// <summary>
        /// Merges a settings body onto the current settings: properties the body names (matched without regard to case,
        /// nested objects merged recursively) replace the current values; everything else keeps its current value.
        /// </summary>
        /// <param name="body">The request body (a JSON object).</param>
        /// <returns>The merged DTO, or null when the body is not a JSON object.</returns>
        /// <exception cref="JsonException">Thrown when the body is not valid JSON.</exception>
        internal static SettingsDto? MergeOntoCurrent(string body)
        {
            JsonNode? incoming = JsonNode.Parse(body);
            if (!(incoming is JsonObject incomingObject))
            {
                return null;
            }

            JsonObject current = JsonSerializer.SerializeToNode(SettingsDto.FromSettings(SettingsLoader.LoadSettings()))!.AsObject();
            Merge(current, incomingObject);
            return current.Deserialize<SettingsDto>(_JsonOptions);
        }

        private static void Merge(JsonObject target, JsonObject source)
        {
            foreach (KeyValuePair<string, JsonNode?> property in source.ToList())
            {
                string? key = null;
                foreach (KeyValuePair<string, JsonNode?> existing in target)
                {
                    if (string.Equals(existing.Key, property.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        key = existing.Key;
                        break;
                    }
                }

                key ??= property.Key;
                if (property.Value is JsonObject sourceChild && target[key] is JsonObject targetChild)
                {
                    Merge(targetChild, sourceChild);
                }
                else
                {
                    target[key] = property.Value?.DeepClone();
                }
            }
        }
    }
}
