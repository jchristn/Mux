namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json.Nodes;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;

    /// <summary>
    /// Converts between stored endpoints and the REST shapes: the masked <see cref="EndpointDto"/>, a create body, a
    /// <see cref="EndpointPatchRequest"/>, and the masked or raw <c>endpoints.json</c> export. Secrets never leave
    /// through the DTO: the key is reported only as <c>apiKeySet</c>, header values as <c>valueSet</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class EndpointDtoMapper
    {
        #region Public-Members

        /// <summary>
        /// The masked value for a stored secret in the default export (D21).
        /// </summary>
        public const string SecretSet = "set";

        /// <summary>
        /// The masked value for an absent secret in the default export (D21).
        /// </summary>
        public const string SecretNotSet = "not set";

        #endregion

        #region Public-Methods

        /// <summary>
        /// The masked DTO of a stored endpoint, with its revision.
        /// </summary>
        /// <param name="e">The endpoint.</param>
        /// <returns>The DTO.</returns>
        /// <exception cref="ArgumentNullException">e is null.</exception>
        public static EndpointDto ToDto(EndpointConfig e)
        {
            if (e == null) throw new ArgumentNullException(nameof(e));
            string? effortLevel = e.ReasoningEffort?.Level?.ToString()?.ToLowerInvariant();
            EndpointDto dto = new EndpointDto
            {
                Id = e.Id,
                Revision = String.IsNullOrEmpty(e.Id) ? null : EndpointFields.Revision(e),
                SyncExclude = e.SyncExclude,
                Name = e.Name,
                AdapterType = e.AdapterType.ToKebab(),
                BaseUrl = e.BaseUrl ?? string.Empty,
                Model = e.Model ?? string.Empty,
                IsDefault = e.IsDefault,
                MaxTokens = e.MaxTokens,
                Temperature = e.Temperature,
                ContextWindow = e.ContextWindow,
                TimeoutMs = e.TimeoutMs,
                AutoApproveTools = e.AutoApproveTools,
                ToolAutoApproveSeconds = e.ToolAutoApproveSeconds,
                MaxAgentIterations = e.MaxAgentIterations,
                ShowThinking = e.ShowThinking,
                ReasoningEffort = effortLevel,
                ApiKeySet = !string.IsNullOrWhiteSpace(e.ApiKey),
                ApiKey = null,
                Region = e.Region,
                Project = e.Project,
                ApiVersion = e.ApiVersion,
                AuthPlacement = AuthPlacementEnumConverter.ToWire(e.AuthPlacement),
                AuthParameterName = e.AuthParameterName
            };

            if (e.Headers != null)
            {
                foreach (KeyValuePair<string, string> header in e.Headers)
                {
                    dto.Headers.Add(new HeaderDto { Key = header.Key, Value = string.Empty, ValueSet = !string.IsNullOrEmpty(header.Value) });
                }
            }

            return dto;
        }

        /// <summary>
        /// A new endpoint from a create body. The id is ignored (the server mints one); blank header values are dropped.
        /// </summary>
        /// <param name="dto">The body.</param>
        /// <returns>The endpoint.</returns>
        /// <exception cref="InvalidInputException">The name is blank or the adapter type is unknown.</exception>
        public static EndpointConfig FromCreate(EndpointDto dto)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));
            if (String.IsNullOrWhiteSpace(dto.Name)) throw InvalidInputException.Required("name");
            EndpointConfig config = new EndpointConfig
            {
                Name = dto.Name.Trim(),
                AdapterType = ParseAdapter(dto.AdapterType),
                BaseUrl = dto.BaseUrl ?? string.Empty,
                Model = dto.Model ?? string.Empty,
                IsDefault = dto.IsDefault,
                MaxTokens = dto.MaxTokens,
                Temperature = dto.Temperature,
                ContextWindow = dto.ContextWindow,
                TimeoutMs = dto.TimeoutMs,
                AutoApproveTools = dto.AutoApproveTools,
                ToolAutoApproveSeconds = dto.ToolAutoApproveSeconds,
                MaxAgentIterations = dto.MaxAgentIterations,
                ShowThinking = dto.ShowThinking,
                ReasoningEffort = ParseEffort(dto.ReasoningEffort, null),
                ApiKey = string.IsNullOrWhiteSpace(dto.ApiKey) ? null : dto.ApiKey,
                Region = Blank(dto.Region),
                Project = Blank(dto.Project),
                ApiVersion = Blank(dto.ApiVersion),
                AuthPlacement = AuthPlacementEnumConverter.Parse(dto.AuthPlacement),
                AuthParameterName = Blank(dto.AuthParameterName)?.Trim(),
                SyncExclude = dto.SyncExclude,
                Headers = new Dictionary<string, string>()
            };

            foreach (HeaderDto header in dto.Headers ?? new List<HeaderDto>())
            {
                if (string.IsNullOrWhiteSpace(header.Key)) continue;
                config.Headers[header.Key.Trim()] = header.Value ?? string.Empty;
            }

            return config;
        }

        /// <summary>
        /// The <see cref="EndpointPatch"/> for a patch body against the endpoint as stored now. Blank secrets keep the
        /// stored values.
        /// </summary>
        /// <param name="request">The body.</param>
        /// <param name="prior">The endpoint as stored now.</param>
        /// <returns>The patch; empty when the body changes nothing.</returns>
        /// <exception cref="InvalidInputException">A value is invalid.</exception>
        public static EndpointPatch ToPatch(EndpointPatchRequest request, EndpointConfig prior)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (prior == null) throw new ArgumentNullException(nameof(prior));
            EndpointPatch patch = new EndpointPatch();
            if (request.Name != null)
            {
                if (String.IsNullOrWhiteSpace(request.Name)) throw InvalidInputException.Required("name");
                patch.Set("name", request.Name.Trim());
            }

            if (request.AdapterType != null) patch.Set("adapterType", ParseAdapter(request.AdapterType).ToKebab());
            if (request.BaseUrl != null) patch.Set("baseUrl", request.BaseUrl);
            if (request.Model != null) patch.Set("model", request.Model);
            if (request.IsDefault.HasValue) patch.Set("isDefault", request.IsDefault.Value);
            if (request.MaxTokens.HasValue) patch.Set("maxTokens", request.MaxTokens.Value);
            if (request.Temperature.HasValue) patch.Set("temperature", request.Temperature.Value);
            if (request.ContextWindow.HasValue) patch.Set("contextWindow", request.ContextWindow.Value);
            if (request.TimeoutMs.HasValue) patch.Set("timeoutMs", request.TimeoutMs.Value);
            if (request.AutoApproveTools.HasValue) patch.Set("autoApproveTools", request.AutoApproveTools.Value);
            if (request.ToolAutoApproveSeconds.HasValue) patch.Set("toolAutoApproveSeconds", request.ToolAutoApproveSeconds.Value > 0 ? request.ToolAutoApproveSeconds.Value : null);
            if (request.MaxAgentIterations.HasValue) patch.Set("maxAgentIterations", request.MaxAgentIterations.Value > 0 ? request.MaxAgentIterations.Value : null);
            if (request.ShowThinking.HasValue) patch.Set("showThinking", request.ShowThinking.Value);
            if (request.ReasoningEffort != null) patch.Set("reasoningEffort", ParseEffort(request.ReasoningEffort, prior.ReasoningEffort));
            if (!String.IsNullOrWhiteSpace(request.ApiKey)) patch.Set("apiKey", request.ApiKey);
            if (request.Region != null) patch.Set("region", Blank(request.Region));
            if (request.Project != null) patch.Set("project", Blank(request.Project));
            if (request.ApiVersion != null) patch.Set("apiVersion", Blank(request.ApiVersion));
            if (request.AuthPlacement != null) patch.Set("authPlacement", AuthPlacementEnumConverter.ToWire(AuthPlacementEnumConverter.Parse(request.AuthPlacement)));
            if (request.AuthParameterName != null) patch.Set("authParameterName", Blank(request.AuthParameterName)?.Trim());
            if (request.SyncExclude.HasValue) patch.Set("syncExclude", request.SyncExclude.Value);
            if (request.Headers != null) patch.Set("headers", MergeHeaders(request.Headers, prior.Headers));
            return patch;
        }

        /// <summary>
        /// The whole <c>endpoints.json</c> document for an export: <c>{ "endpoints": [ ... ] }</c> in the file's own
        /// field names. Masked, the key and header values read <see cref="SecretSet"/> or <see cref="SecretNotSet"/>.
        /// </summary>
        /// <param name="endpoints">The stored endpoints.</param>
        /// <param name="masked">True to mask secrets (D21).</param>
        /// <returns>The JSON text.</returns>
        public static string ToExport(IEnumerable<EndpointConfig> endpoints, bool masked)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            JsonArray items = new JsonArray();
            foreach (EndpointConfig endpoint in endpoints)
            {
                JsonObject json = EndpointFields.ToJson(endpoint);
                if (masked)
                {
                    json["apiKey"] = String.IsNullOrEmpty(endpoint.ApiKey) ? SecretNotSet : SecretSet;
                    if (json["headers"] is JsonObject headers)
                    {
                        foreach (string key in headers.Select(h => h.Key).ToList())
                        {
                            string? value = endpoint.Headers != null && endpoint.Headers.TryGetValue(key, out string? v) ? v : null;
                            headers[key] = String.IsNullOrEmpty(value) ? SecretNotSet : SecretSet;
                        }
                    }
                }

                items.Add(json);
            }

            JsonObject document = new JsonObject { ["endpoints"] = items };
            return document.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        }

        /// <summary>
        /// Parse an adapter type name.
        /// </summary>
        /// <param name="value">The name, for example <c>openai</c>.</param>
        /// <returns>The adapter.</returns>
        /// <exception cref="InvalidInputException">The name is unknown.</exception>
        public static AdapterTypeEnum ParseAdapter(string? value)
        {
            if (String.IsNullOrWhiteSpace(value)) return AdapterTypeEnum.Ollama;
            if (AdapterTypeEnumConverter.TryParse(value, out AdapterTypeEnum adapter)) return adapter;
            throw InvalidInputException.ForField("adapterType", "Invalid", "'" + value + "' is not a known adapter type.");
        }

        #endregion

        #region Private-Methods

        private static string? Blank(string? value)
        {
            return String.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static ReasoningEffortConfig? ParseEffort(string? value, ReasoningEffortConfig? prior)
        {
            if (String.IsNullOrWhiteSpace(value) || value.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) return null;
            if (!Enum.TryParse(value.Trim(), true, out ReasoningLevelEnum level) || !Enum.IsDefined(typeof(ReasoningLevelEnum), level))
            {
                throw InvalidInputException.ForField("reasoningEffort", "Invalid", "'" + value + "' is not a reasoning effort level.");
            }

            ReasoningEffortConfig effort = prior?.Clone() ?? new ReasoningEffortConfig();
            effort.Level = level;
            return effort;
        }

        private static Dictionary<string, string> MergeHeaders(List<HeaderDto> headers, Dictionary<string, string>? prior)
        {
            Dictionary<string, string> merged = new Dictionary<string, string>();
            foreach (HeaderDto header in headers)
            {
                if (header == null || string.IsNullOrWhiteSpace(header.Key)) continue;
                string key = header.Key.Trim();
                if (!string.IsNullOrEmpty(header.Value)) merged[key] = header.Value;
                else if (prior != null && prior.TryGetValue(key, out string? priorValue)) merged[key] = priorValue;
                else merged[key] = string.Empty;
            }

            return merged;
        }

        #endregion
    }
}
