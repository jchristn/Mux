namespace Mux.Core.Llm
{
    using System.Collections.Generic;
    using System.Net.Http;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Utility;

    /// <summary>
    /// Applies an endpoint's custom headers and API key placement (bearer, named header, or query parameter) to the
    /// mux-owned transport, and resolves the <c>${VAR}</c> references its values may hold. Stateless and thread safe.
    /// </summary>
    internal static class EndpointTransportAuth
    {
        /// <summary>
        /// Adds the endpoint's custom headers, and its API key when placed in a named header, to a transport.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration. Must not be null.</param>
        /// <param name="httpClient">The transport whose default request headers are extended. Must not be null.</param>
        internal static void ApplyEndpointHeaders(EndpointConfig endpoint, HttpClient httpClient)
        {
            if (endpoint.Headers != null)
            {
                foreach (KeyValuePair<string, string> header in endpoint.Headers)
                {
                    if (!string.IsNullOrEmpty(header.Key))
                    {
                        httpClient.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }
            }

            // Header auth placement (OpenAI-family only): send the API key as a caller-named header. An
            // explicit Headers entry with the same name (added above) wins, so a hand-crafted header is never
            // clobbered by the generated one.
            if (IsOpenAiFamilyAdapter(endpoint.AdapterType)
                && endpoint.AuthPlacement == AuthPlacementEnum.Header
                && !string.IsNullOrWhiteSpace(endpoint.AuthParameterName))
            {
                string? key = ResolveConfigValue(endpoint.ApiKey);
                if (!string.IsNullOrEmpty(key)
                    && !httpClient.DefaultRequestHeaders.Contains(endpoint.AuthParameterName!))
                {
                    httpClient.DefaultRequestHeaders.TryAddWithoutValidation(endpoint.AuthParameterName!, key);
                }
            }
        }

        /// <summary>
        /// Builds a query-string auth handler when the endpoint (an OpenAI-family adapter) requests query placement and
        /// has both a key and a parameter name.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration. Must not be null.</param>
        /// <returns>The handler, or null when none is to be installed.</returns>
        internal static DelegatingHandler? BuildQueryStringAuthHandler(EndpointConfig endpoint)
        {
            if (!IsOpenAiFamilyAdapter(endpoint.AdapterType)
                || endpoint.AuthPlacement != AuthPlacementEnum.Query
                || string.IsNullOrWhiteSpace(endpoint.AuthParameterName))
            {
                return null;
            }

            string? key = ResolveConfigValue(endpoint.ApiKey);
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            return new QueryStringAuthHandler(endpoint.AuthParameterName!, key!);
        }

        /// <summary>
        /// The bearer key to hand a PolyPrompt OpenAI-family client: the resolved key only when placement is bearer. For
        /// header and query placement the key is applied to the transport instead, so the client must not also send an
        /// Authorization header.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration. Must not be null.</param>
        /// <param name="resolvedApiKey">The API key with its references expanded, or null.</param>
        /// <returns>The key, or null when the client must not send one.</returns>
        internal static string? OpenAiFamilyBearerKey(EndpointConfig endpoint, string? resolvedApiKey)
        {
            return endpoint.AuthPlacement == AuthPlacementEnum.Bearer ? resolvedApiKey : null;
        }

        /// <summary>
        /// Expands the environment references in a configuration value.
        /// </summary>
        /// <param name="value">The configured value, or null.</param>
        /// <returns>The expanded value, or null when the configured value is blank.</returns>
        internal static string? ResolveConfigValue(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return SettingsLoader.ExpandEnvironmentVariables(value);
        }

        // The Chat Completions adapters and Ollama honor the configurable auth placement. The openai adapter
        // speaks the OpenAI Responses API and always sends a bearer key (SettingsLoader warns when placement is
        // set on it); native adapters (anthropic, gemini, azure-openai, vertex, bedrock, xai) carry a fixed
        // credential scheme and ignore placement.
        private static bool IsOpenAiFamilyAdapter(AdapterTypeEnum type)
        {
            return type == AdapterTypeEnum.Vllm
                || type == AdapterTypeEnum.OpenAiCompatible
                || type == AdapterTypeEnum.Ollama;
        }
    }
}
