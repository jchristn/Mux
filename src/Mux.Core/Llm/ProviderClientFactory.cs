namespace Mux.Core.Llm
{
    using System;
    using System.Collections.Generic;
    using System.Net.Http;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using PolyPrompt.Auth;
    using PolyPrompt.Clients;
    using SyslogLogging;

    /// <summary>
    /// Creates the PolyPrompt provider client for an endpoint's adapter, with its credentials, base URL, and timeout
    /// resolved from the endpoint configuration. Thread safe.
    /// </summary>
    internal static class ProviderClientFactory
    {
        private static readonly LoggingModule SilentLogging = CreateSilentLogging();

        /// <summary>
        /// Creates the provider client for an endpoint. The client uses, and never disposes, the given transport.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration. Must not be null.</param>
        /// <param name="httpClient">The transport the client sends through. Must not be null.</param>
        /// <returns>The provider client, owned by the caller.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the endpoint lacks a value its adapter requires.</exception>
        internal static ProviderClientBase Create(EndpointConfig endpoint, HttpClient httpClient)
        {
            ProviderClientBase client;

            // The PolyPrompt client shares mux's transport (certificate policy, per-endpoint headers, and the
            // query-string auth handler) and never disposes it; LlmClient owns and disposes it. Streaming
            // responses stay open for minutes, so per-request timeouts are enforced by PolyPrompt via TimeoutMs.
            int timeoutMs = endpoint.TimeoutMs > 0 ? endpoint.TimeoutMs : 120000;
            ClientOptions options = new ClientOptions { HttpClient = httpClient, Logging = SilentLogging, TimeoutMs = timeoutMs };

            // API keys and cloud coordinates may be stored as ${VAR} references; resolve them the same way
            // header values are resolved so the client receives literal secrets.
            string? apiKey = EndpointTransportAuth.ResolveConfigValue(endpoint.ApiKey);

            switch (endpoint.AdapterType)
            {
                case AdapterTypeEnum.Ollama:
                    // The Ollama adapter speaks Ollama's native API (/api/chat) at the server root; PolyPrompt 4
                    // strips a trailing /v1 itself, and mux normalizes it too for older configurations. A local
                    // Ollama needs no key; an authenticated gateway gets the key by the endpoint's auth placement
                    // (bearer here, header or query on the shared transport).
                    client = new OllamaClient(NormalizeOllamaBaseUrl(endpoint.BaseUrl), EndpointTransportAuth.OpenAiFamilyBearerKey(endpoint, apiKey), options);
                    break;
                case AdapterTypeEnum.OllamaCloud:
                    // Cloud has a fixed endpoint and bearer scheme; never inherit local/custom auth placement.
                    client = new OllamaCloudClient(RequireKey(endpoint, apiKey, "OLLAMA_API_KEY"), options: options);
                    break;
                case AdapterTypeEnum.XAi:
                    client = new XAiClient(RequireKey(endpoint, apiKey, "XAI_API_KEY"), DefaultIfBlank(endpoint.BaseUrl, "https://api.x.ai/v1"), options);
                    break;
                case AdapterTypeEnum.OpenAi:
                    // OpenAI speaks the Responses API, which carries encrypted reasoning across tool calls in
                    // ProviderState. It always authenticates with a bearer key. Servers that implement only
                    // Chat Completions belong on the openai-compatible adapter (SettingsLoader warns when an
                    // openai endpoint points elsewhere, and PolyPrompt's 404 error says so too).
                    client = new OpenAiClient(RequireKey(endpoint, apiKey, "OPENAI_API_KEY"), DefaultIfBlankOrNull(endpoint.BaseUrl), options);
                    break;
                case AdapterTypeEnum.Anthropic:
                    // Anthropic authenticates with an API key sent as x-api-key. A blank base URL falls back
                    // to the public API root.
                    client = new AnthropicClient(RequireKey(endpoint, apiKey, "ANTHROPIC_API_KEY"), DefaultIfBlankOrNull(endpoint.BaseUrl), options);
                    break;
                case AdapterTypeEnum.Gemini:
                    // Gemini (AI Studio) authenticates with the x-goog-api-key header, sent by the client.
                    client = new GeminiClient(RequireKey(endpoint, apiKey, "GEMINI_API_KEY", "GOOGLE_API_KEY"), DefaultIfBlankOrNull(endpoint.BaseUrl), options);
                    break;
                case AdapterTypeEnum.AzureOpenAi:
                    // Azure OpenAI uses the v1 API: the resource endpoint, the deployment sent as the model, and
                    // an api-key header. api-version is no longer used.
                    if (string.IsNullOrWhiteSpace(endpoint.BaseUrl))
                        throw new InvalidOperationException($"Endpoint '{endpoint.Name}' (azure-openai) requires a baseUrl set to the Azure resource endpoint, e.g. https://my-resource.openai.azure.com.");
                    if (string.IsNullOrWhiteSpace(endpoint.Model))
                        throw new InvalidOperationException($"Endpoint '{endpoint.Name}' (azure-openai) requires a model set to the Azure deployment name.");
                    client = new AzureOpenAiClient(endpoint.BaseUrl, RequireKey(endpoint, apiKey), options);
                    break;
                case AdapterTypeEnum.Vertex:
                {
                    // Vertex needs an explicit project and region; credentials come from Application Default
                    // Credentials (GOOGLE_APPLICATION_CREDENTIALS or the metadata server), not from config.
                    string project = EndpointTransportAuth.ResolveConfigValue(endpoint.Project) ?? string.Empty;
                    string region = EndpointTransportAuth.ResolveConfigValue(endpoint.Region) ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(project) || string.IsNullOrWhiteSpace(region))
                        throw new InvalidOperationException($"Endpoint '{endpoint.Name}' (vertex) requires both 'project' and 'region'. Credentials come from Application Default Credentials (set GOOGLE_APPLICATION_CREDENTIALS).");
                    client = new VertexAiClient(project, region, new AdcCredential(), DefaultIfBlankOrNull(endpoint.BaseUrl), options);
                    break;
                }
                case AdapterTypeEnum.Bedrock:
                {
                    // Bedrock needs a region; AWS credentials are resolved from the standard AWS_* environment
                    // variables and SigV4-signed per request by PolyPrompt.
                    string region = EndpointTransportAuth.ResolveConfigValue(endpoint.Region) ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(region))
                        throw new InvalidOperationException($"Endpoint '{endpoint.Name}' (bedrock) requires a 'region'. Credentials come from the AWS environment (AWS_ACCESS_KEY_ID / AWS_SECRET_ACCESS_KEY / AWS_SESSION_TOKEN).");
                    client = new BedrockClient(region, new EnvironmentAwsCredential(region), DefaultIfBlankOrNull(endpoint.BaseUrl), options);
                    break;
                }
                case AdapterTypeEnum.Vllm:
                case AdapterTypeEnum.OpenAiCompatible:
                default:
                    // Chat Completions servers authenticate by the endpoint's auth placement. Bearer placement
                    // hands the key to the client (sent as Authorization: Bearer); header and query placements
                    // are applied to mux's transport instead (see the LlmClient constructor), which keeps mux's rules that
                    // an explicit Headers entry wins and an existing query parameter is not duplicated. A
                    // hand-written Authorization entry in Headers still works when no API key is set.
                    client = new OpenAiCompatibleClient(endpoint.BaseUrl, EndpointTransportAuth.OpenAiFamilyBearerKey(endpoint, apiKey), options);
                    break;
            }

            if (!string.IsNullOrWhiteSpace(endpoint.Model) && client.Defaults.Completion != null)
            {
                client.Defaults.Completion.Model = endpoint.Model;
            }

            client.TimeoutMs = timeoutMs;
            return client;
        }

        // The key a keyed native client requires: the endpoint's own key, else the first set environment
        // fallback. PolyPrompt 4 rejects a blank key at construction, so fail here with a message that names
        // the endpoint and where the key can come from.
        private static string RequireKey(EndpointConfig endpoint, string? apiKey, params string[] environmentFallbacks)
        {
            if (!string.IsNullOrWhiteSpace(apiKey)) return apiKey!;

            // Before 1.8 an openai endpoint could authenticate with a hand-written Authorization header and no
            // apiKey; keep that working by taking the bearer token from the header.
            if (endpoint.AdapterType == AdapterTypeEnum.OpenAi && endpoint.Headers != null)
            {
                foreach (KeyValuePair<string, string> header in endpoint.Headers)
                {
                    if (!string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase)) continue;
                    string value = (EndpointTransportAuth.ResolveConfigValue(header.Value) ?? string.Empty).Trim();
                    if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && value.Length > 7) return value.Substring(7).Trim();
                }
            }

            foreach (string name in environmentFallbacks)
            {
                string? value = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }

            string adapter = endpoint.AdapterType.ToKebab();
            string where = environmentFallbacks.Length == 0
                ? "set apiKey"
                : "set apiKey or the " + string.Join(" or ", environmentFallbacks) + " environment variable";
            throw new InvalidOperationException($"Endpoint '{endpoint.Name}' ({adapter}) requires an API key: {where}.");
        }

        private static string DefaultIfBlank(string? value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value!;
        }

        private static string? DefaultIfBlankOrNull(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static string NormalizeOllamaBaseUrl(string? baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                return baseUrl ?? string.Empty;
            }

            string trimmed = baseUrl.TrimEnd('/');
            if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - "/v1".Length);
            }

            return trimmed;
        }

        private static LoggingModule CreateSilentLogging()
        {
            // PolyPrompt logs warnings on request failures; console output would corrupt the interactive
            // TUI, so route the shared logging module to nothing.
            LoggingModule logging = new LoggingModule();
            try
            {
                logging.Settings.EnableConsole = false;
            }
            catch (Exception)
            {
            }

            return logging;
        }
    }
}
