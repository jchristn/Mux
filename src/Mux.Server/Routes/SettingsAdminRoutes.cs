namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Server.Administration;
    using Mux.Server.Documentation;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver;
    using WatsonWebserver.Core;
    using WatsonWebserver.Core.OpenApi;

    /// <summary>
    /// Settings administration: <c>GET /v3.0/api/settings/fields</c> (metadata and values, secrets masked),
    /// <c>PATCH /v3.0/api/settings</c> (validated partial update with per-field errors, audited), and
    /// <c>POST /v3.0/api/restart</c> (asks the host to restart the server, audited).
    /// </summary>
    public sealed class SettingsAdminRoutes
    {
        #region Private-Members

        private readonly ServerAdministration _Admin;
        private readonly SemaphoreSlim _WriteLock = new SemaphoreSlim(1, 1);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="admin">The server's administration state.</param>
        /// <exception cref="ArgumentNullException">admin is null.</exception>
        public SettingsAdminRoutes(ServerAdministration admin)
        {
            _Admin = admin ?? throw new ArgumentNullException(nameof(admin));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register the routes (authenticated, in the route table).
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, "/v3.0/api/settings/fields", RouteOperationEnum.Read, AdministrationApiDoc.SettingsFields, FieldsAsync);
            routes.Add(HttpMethod.PATCH, "/v3.0/api/settings", RouteOperationEnum.Admin, AdministrationApiDoc.SettingsPatch, PatchAsync);
            routes.Add(HttpMethod.POST, "/v3.0/api/restart", RouteOperationEnum.Admin, AdministrationApiDoc.Restart, RestartAsync);
        }

        /// <summary>
        /// Build the field list for the settings in effect.
        /// </summary>
        /// <param name="effective">The settings in effect (environment overrides applied).</param>
        /// <param name="pendingRestart">Paths waiting for a restart.</param>
        /// <returns>One entry per catalog field.</returns>
        public static List<SettingsFieldInfo> DescribeFields(MuxSettings effective, IReadOnlyList<string> pendingRestart)
        {
            if (effective == null) throw new ArgumentNullException(nameof(effective));
            MuxSettings defaults = new MuxSettings();
            List<SettingsFieldInfo> fields = new List<SettingsFieldInfo>();
            foreach (SettingsField field in SettingsCatalog.All)
            {
                fields.Add(new SettingsFieldInfo
                {
                    Path = field.Path,
                    Section = field.Section,
                    Type = JsonNamingPolicy.CamelCase.ConvertName(field.Type.ToString()),
                    ApplyMode = JsonNamingPolicy.CamelCase.ConvertName(field.ApplyMode.ToString()),
                    RestartRequired = field.ApplyMode == SettingsApplyModeEnum.Restart,
                    PendingRestart = pendingRestart != null && pendingRestart.Contains(field.Path),
                    Secret = field.Secret,
                    SecretSet = field.Secret ? (object?)field.Display(effective) as string == SettingsField.SecretSetMask : (bool?)null,
                    Value = field.Display(effective),
                    Default = field.Display(defaults),
                    Minimum = field.Minimum,
                    Maximum = field.Maximum,
                    AllowedValues = field.AllowedValues.Count == 0 ? null : new List<string>(field.AllowedValues),
                    Format = JsonNamingPolicy.CamelCase.ConvertName(field.Format.ToString()),
                    EnvironmentVariable = field.EnvironmentVariable,
                    EnvOverridden = field.IsEnvironmentOverridden(),
                    Description = field.Description
                });
            }

            return fields;
        }

        #endregion

        #region Private-Methods

        private Task FieldsAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                SettingsFieldsResponse response = new SettingsFieldsResponse();
                Fill(response, SettingsLoader.LoadSettings());
                await AdminHttp.SendJsonAsync(ctx, 200, response).ConfigureAwait(false);
            });
        }

        private Task PatchAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                string body = ctx.Request.DataAsString ?? string.Empty;
                if (String.IsNullOrWhiteSpace(body)) throw new ApiValidationException("body", "Required", "A settings object is required.");
                JsonDocument document;
                try
                {
                    document = JsonDocument.Parse(body);
                }
                catch (JsonException e)
                {
                    throw new ApiValidationException("body", "InvalidJson", "The body is not valid JSON: " + e.Message);
                }

                SettingsUpdate update;
                MuxSettings saved;
                SettingsStore store = new SettingsStore(SettingsLoader.GetConfigDirectory());
                await _WriteLock.WaitAsync(ctx.Token).ConfigureAwait(false);
                try
                {
                    using (document)
                    {
                        saved = store.LoadPersisted();
                        update = SettingsUpdater.Prepare(document.RootElement, saved, SettingsLoader.LoadSettings());
                    }

                    if (!update.IsValid)
                    {
                        string message = update.Errors.Count == 1 ? update.Errors[0].Message : update.Errors.Count + " settings are invalid.";
                        throw new ApiValidationException(message, update.Errors.Select(e => e.ToFieldError()).ToList());
                    }

                    if (update.Changes.Count > 0 && !await PersistAsync(ctx, store, saved, update).ConfigureAwait(false)) return;
                }
                finally
                {
                    _WriteLock.Release();
                }

                List<string> changed = update.Changes.Select(c => c.Field.Path).ToList();
                List<string> restart = update.Changes.Where(c => c.Field.ApplyMode == SettingsApplyModeEnum.Restart).Select(c => c.Field.Path).ToList();
                ApplyLive(update);
                _Admin.MarkPendingRestart(restart);
                if (changed.Count > 0 && _Admin.Audit != null)
                {
                    await _Admin.Audit.RecordAsync(AuditEventTypes.SettingsUpdated, AuditRecorder.Success, ctx, "settings", String.Join(",", changed), null, ctx.Token).ConfigureAwait(false);
                    if (changed.Contains("rest.apiKey")) await _Admin.Audit.RecordAsync(AuditEventTypes.KeyChanged, AuditRecorder.Success, ctx, "rest.apiKey", null, null, ctx.Token).ConfigureAwait(false);
                }

                SettingsUpdateResponse response = new SettingsUpdateResponse { Changed = changed, RestartRequired = restart };
                Fill(response, SettingsLoader.LoadSettings());
                await AdminHttp.SendJsonAsync(ctx, 200, response).ConfigureAwait(false);
            });
        }

        private Task RestartAsync(HttpContextBase ctx)
        {
            return AdminHttp.RunAsync(ctx, async () =>
            {
                if (!_Admin.RestartAvailable)
                {
                    await AdminHttp.SendErrorAsync(ctx, 409, AdminHttp.Error(ErrorCodes.RestartUnavailable, "This host cannot restart the server. Restart mux serve, the tray agent, or the desktop app yourself.")).ConfigureAwait(false);
                    return;
                }

                if (_Admin.Audit != null) await _Admin.Audit.RecordAsync(AuditEventTypes.ServerRestart, AuditRecorder.Success, ctx, "server", String.Join(",", _Admin.PendingRestart), null, ctx.Token).ConfigureAwait(false);
                await AdminHttp.SendJsonAsync(ctx, 202, new RestartResponse { PendingRestart = new List<string>(_Admin.PendingRestart) }).ConfigureAwait(false);
                _Admin.RequestRestart();
            });
        }

        // Saves to the persisted copy (never writing environment-overridden values). Mux Cloud's connect switch is
        // written only through UpdateCloud, which the regular save preserves on purpose.
        private static async Task<bool> PersistAsync(HttpContextBase ctx, SettingsStore store, MuxSettings saved, SettingsUpdate update)
        {
            try
            {
                SettingsUpdater.Apply(saved, update);
                await store.SaveAsync(saved, ctx.Token).ConfigureAwait(false);
                SettingsChange? cloud = update.Changes.FirstOrDefault(c => c.Field.Path == "cloud.enabled");
                if (cloud != null)
                {
                    bool enabled = cloud.Value is bool b && b;
                    await store.UpdateCloudAsync(c => c.Enabled = enabled, ctx.Token).ConfigureAwait(false);
                }

                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                await AdminHttp.SendErrorAsync(ctx, 409, AdminHttp.Error(ErrorCodes.SettingsNotWritable, "settings.json could not be written: " + e.Message)).ConfigureAwait(false);
                return false;
            }
        }

        // Request history settings are read from the running server's settings on each request, so they apply at once.
        private void ApplyLive(SettingsUpdate update)
        {
            MuxSettings running = new MuxSettings { Rest = _Admin.Running };
            foreach (SettingsChange change in update.Changes)
            {
                if (change.Field.Path.StartsWith("rest.requestHistory.", StringComparison.Ordinal)) change.Field.Write(running, change.Value);
            }
        }

        // The listener settings in effect are the running server's (command-line and MUX_REST_* overrides included)
        // until a saved change waits for a restart; then the saved value is shown with pendingRestart set.
        private void Fill(SettingsFieldsResponse response, MuxSettings effective)
        {
            response.PendingRestart = new List<string>(_Admin.PendingRestart);
            MuxSettings running = new MuxSettings { Rest = _Admin.Running };
            foreach (SettingsField field in SettingsCatalog.All)
            {
                if (!field.Path.StartsWith("rest.", StringComparison.Ordinal) || response.PendingRestart.Contains(field.Path)) continue;
                field.Write(effective, field.Read(running));
            }

            response.RestartAvailable = _Admin.RestartAvailable;
            response.Fields = DescribeFields(effective, response.PendingRestart);
        }

        #endregion
    }
}
