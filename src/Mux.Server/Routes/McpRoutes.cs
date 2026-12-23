namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Tools;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// CRUD over the configured MCP servers, backed by <see cref="McpServerMutations"/>. The auth
    /// secret (bearer token or API-key value) is never sent to the client; a blank secret on write preserves
    /// the stored value. Per-record routes under <c>/v3.0/api/mcp-servers</c>, plus validation of a saved server
    /// (<c>/{id}/validate</c>) or an unsaved definition (<c>/validate</c>).
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class McpRoutes
    {
        #region Private-Members

        private readonly ConfigRecordRoutes<McpServersFile, McpServerConfig, McpServerDto> _Records = new ConfigRecordRoutes<McpServersFile, McpServerConfig, McpServerDto>(
            "/v3.0/api/mcp-servers", "MCP server",
            origin => new McpServerMutations(SettingsLoader.GetConfigDirectory(), origin),
            ToDto, FromDto,
            new ListPager<McpServerDto>().Sort("name", s => s.Name).Sort("transport", s => s.Transport).Search(s => s.Name).Search(s => s.Command).Search(s => s.Url),
            Documentation.McpApiDoc.Records);

        #endregion

        #region Public-Methods

        /// <summary>Register routes.</summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            _Records.Register(routes);
            routes.Add(HttpMethod.POST, "/v3.0/api/mcp-servers/validate", RouteOperationEnum.Execute, Documentation.McpApiDoc.Validate, ValidateUnsavedAsync);
            routes.Add(HttpMethod.POST, "/v3.0/api/mcp-servers/{id}/validate", RouteOperationEnum.Execute, Documentation.McpApiDoc.ValidateSaved, ValidateSavedAsync);
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Connects to one MCP server, lists its tools, and reports the outcome with full failure details.
        /// </summary>
        /// <param name="config">The server to validate.</param>
        /// <param name="timeout">How long to wait.</param>
        /// <param name="cancellationToken">Cancels the attempt.</param>
        /// <returns>The validation result.</returns>
        internal static async Task<McpValidateResponseDto> ValidateAsync(McpServerConfig config, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Stopwatch watch = Stopwatch.StartNew();
            McpValidateResponseDto response = new McpValidateResponseDto
            {
                Name = config.Name,
                Method = config.Transport == McpTransportTypeEnum.Http ? "http" : "stdio"
            };

            try
            {
                using (McpToolManager manager = new McpToolManager(new List<McpServerConfig> { config }))
                using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    cts.CancelAfter(timeout);
                    await manager.InitializeAsync(cts.Token).ConfigureAwait(false);
                    McpConnectionResult? result = manager.GetConnectionResults().FirstOrDefault();
                    if (result != null)
                    {
                        response.Connected = result.Connected;
                        response.Method = result.Method;
                        response.ToolCount = result.ToolCount;
                        SplitError(result.Error, result.Details, response);
                    }
                    else
                    {
                        response.Error = "No connection result was reported.";
                    }

                    response.Tools = manager.GetToolDefinitions().Select(t => t.Name).ToList();
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                response.Connected = false;
                response.Error = "Validation of MCP server '" + config.Name + "' timed out after " + Math.Round(timeout.TotalSeconds) + " s.";
                response.Details = config.Transport == McpTransportTypeEnum.Http
                    ? "URL: " + McpConnectionDiagnostics.BuildRpcUrl(config.Url, config.McpPath) + "\nThe server accepted the connection but did not finish the MCP handshake in time."
                    : "Command: " + config.Command + "\nThe process did not finish the MCP handshake in time.";
            }
            catch (Exception ex)
            {
                response.Connected = false;
                SplitError(ex.Message, (ex as McpConnectionException)?.Details, response);
            }

            response.ElapsedMs = watch.ElapsedMilliseconds;
            return response;
        }

        private static void SplitError(string? error, string? details, McpValidateResponseDto response)
        {
            if (string.IsNullOrEmpty(error))
            {
                return;
            }

            string normalized = error.Replace("\r\n", "\n");
            int newline = normalized.IndexOf('\n');
            response.Error = newline < 0 ? normalized : normalized.Substring(0, newline);
            string rest = newline < 0 ? string.Empty : normalized.Substring(newline + 1);
            response.Details = !string.IsNullOrWhiteSpace(details) ? details!.Replace("\r\n", "\n") : (rest.Length > 0 ? rest : null);
        }

        private object Unauthorized() => new ApiError("Unauthorized", "Authentication required.");

        private static McpServerMutations Mutations() => new McpServerMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Rest);

        #endregion

        #region Private-Methods

        // An unsaved definition: a blank secret uses the value stored under the same name, so an edit form can test
        // its changes without re-entering the secret.
        private static async Task ValidateUnsavedAsync(HttpContextBase ctx)
        {
            McpValidateRequestDto payload = Api.ReadJson<McpValidateRequestDto>(ctx);
            if (payload.Server == null) throw InvalidInputException.Required("server");
            if (String.IsNullOrWhiteSpace(payload.Server.Name)) throw InvalidInputException.Required("server.name");
            McpServerConfig? prior = SettingsLoader.LoadMcpServers().FirstOrDefault(s => string.Equals(s.Name, payload.Server.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            int timeoutSeconds = Math.Clamp(payload.TimeoutSeconds ?? 30, 1, 120);
            McpValidateResponseDto response = await ValidateAsync(FromDto(payload.Server, prior), TimeSpan.FromSeconds(timeoutSeconds), ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, response).ConfigureAwait(false);
        }

        private static async Task ValidateSavedAsync(HttpContextBase ctx)
        {
            string idOrName = Api.Path(ctx, "id");
            McpValidateRequestDto payload = Api.ReadJson<McpValidateRequestDto>(ctx);
            List<McpServerConfig> saved = SettingsLoader.LoadMcpServers();
            McpServerConfig? config = saved.FirstOrDefault(s => string.Equals(s.Id, idOrName, StringComparison.Ordinal))
                ?? saved.FirstOrDefault(s => string.Equals(s.Name, idOrName, StringComparison.OrdinalIgnoreCase));
            if (config == null) throw new ResourceNotFoundException("No MCP server has the id or name '" + idOrName + "'.");
            int timeoutSeconds = Math.Clamp(payload.TimeoutSeconds ?? 30, 1, 120);
            McpValidateResponseDto response = await ValidateAsync(config, TimeSpan.FromSeconds(timeoutSeconds), ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, response).ConfigureAwait(false);
        }

        /// <summary>
        /// Projects a server for a client, masking its auth secret.
        /// </summary>
        /// <param name="s">The server. Must not be null.</param>
        /// <returns>The projection. Never null.</returns>
        internal static McpServerDto ToDto(McpServerConfig s)
        {
            McpAuthConfig auth = s.Auth ?? new McpAuthConfig();
            bool secretSet = !string.IsNullOrWhiteSpace(auth.BearerToken) || !string.IsNullOrWhiteSpace(auth.ApiKeyValue);
            List<string> env = new List<string>();
            if (s.Env != null)
            {
                foreach (KeyValuePair<string, string> kv in s.Env) env.Add(kv.Key + "=" + kv.Value);
            }

            return new McpServerDto
            {
                Name = s.Name,
                Transport = s.Transport == McpTransportTypeEnum.Http ? "http" : "stdio",
                Command = string.IsNullOrWhiteSpace(s.Command) ? null : s.Command,
                Args = s.Args != null ? new List<string>(s.Args) : new List<string>(),
                Env = env,
                Url = string.IsNullOrWhiteSpace(s.Url) ? null : s.Url,
                McpPath = string.IsNullOrWhiteSpace(s.McpPath) ? null : s.McpPath,
                AuthType = AuthKebab(auth.Type),
                AuthHeader = string.IsNullOrWhiteSpace(auth.ApiKeyHeader) ? null : auth.ApiKeyHeader,
                AuthSecretSet = secretSet,
                AuthSecret = null
            };
        }

        private static McpServerConfig FromDto(McpServerDto dto, McpServerConfig? prior)
        {
            McpServerConfig config = new McpServerConfig
            {
                Name = dto.Name.Trim(),
                Transport = string.Equals(dto.Transport, "http", StringComparison.OrdinalIgnoreCase) ? McpTransportTypeEnum.Http : McpTransportTypeEnum.Stdio,
                Command = dto.Command ?? string.Empty,
                Args = dto.Args ?? new List<string>(),
                Env = new Dictionary<string, string>(),
                Url = dto.Url ?? string.Empty,
                McpPath = string.IsNullOrWhiteSpace(dto.McpPath) ? "/mcp" : dto.McpPath
            };

            foreach (string entry in dto.Env ?? new List<string>())
            {
                int eq = (entry ?? string.Empty).IndexOf('=');
                if (eq > 0) config.Env[entry!.Substring(0, eq).Trim()] = entry.Substring(eq + 1);
            }

            McpAuthTypeEnum authType = ParseAuth(dto.AuthType);
            string priorSecret = authType == McpAuthTypeEnum.Bearer
                ? (prior?.Auth?.BearerToken ?? string.Empty)
                : (prior?.Auth?.ApiKeyValue ?? string.Empty);
            string secret = string.IsNullOrWhiteSpace(dto.AuthSecret) ? priorSecret : dto.AuthSecret!;

            config.Auth = new McpAuthConfig
            {
                Type = authType,
                ApiKeyHeader = string.IsNullOrWhiteSpace(dto.AuthHeader) ? "X-API-Key" : dto.AuthHeader!,
                BearerToken = authType == McpAuthTypeEnum.Bearer ? secret : string.Empty,
                ApiKeyValue = authType == McpAuthTypeEnum.ApiKey ? secret : string.Empty
            };

            return config;
        }

        private static string AuthKebab(McpAuthTypeEnum t)
        {
            switch (t)
            {
                case McpAuthTypeEnum.Bearer: return "bearer";
                case McpAuthTypeEnum.ApiKey: return "apikey";
                default: return "none";
            }
        }

        private static McpAuthTypeEnum ParseAuth(string? s)
        {
            switch ((s ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "bearer": return McpAuthTypeEnum.Bearer;
                case "apikey": case "api-key": return McpAuthTypeEnum.ApiKey;
                default: return McpAuthTypeEnum.None;
            }
        }

        #endregion
    }
}
