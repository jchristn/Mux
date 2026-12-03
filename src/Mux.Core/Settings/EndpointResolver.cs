namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// Picks the endpoint a run uses (by name, else the default, else the first, else a local Ollama fallback) and
    /// applies command-line overrides, adapter fixed URLs, header environment expansion, and default quirks.
    /// <para>Thread safety: stateless; the endpoint it returns is changed in place, so do not share it across runs.</para>
    /// </summary>
    public static class EndpointResolver
    {
        #region Public-Methods

        /// <summary>
        /// Resolves the effective endpoint configuration by merging the named or default endpoint
        /// with any CLI overrides.
        /// </summary>
        /// <param name="endpoints">The loaded list of endpoint configurations.</param>
        /// <param name="endpointName">An optional endpoint name to select.</param>
        /// <param name="cliModel">An optional model name override from the CLI.</param>
        /// <param name="cliBaseUrl">An optional base URL override from the CLI.</param>
        /// <param name="cliAdapterType">An optional adapter type override from the CLI.</param>
        /// <param name="cliTemperature">An optional temperature override from the CLI.</param>
        /// <param name="cliMaxTokens">An optional max tokens override from the CLI.</param>
        /// <returns>The fully resolved <see cref="EndpointConfig"/>. This is the selected instance from <paramref name="endpoints"/>, changed in place.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        /// <exception cref="InvalidOperationException">No endpoint has the requested name.</exception>
        public static EndpointConfig Resolve(
            List<EndpointConfig> endpoints,
            string? endpointName,
            string? cliModel,
            string? cliBaseUrl,
            string? cliAdapterType,
            double? cliTemperature,
            int? cliMaxTokens)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            EndpointConfig? selected = null;

            if (!string.IsNullOrWhiteSpace(endpointName))
            {
                selected = endpoints.FirstOrDefault(
                    (EndpointConfig e) => string.Equals(e.Name, endpointName, StringComparison.OrdinalIgnoreCase));

                if (selected == null)
                {
                    throw new InvalidOperationException($"No endpoint named '{endpointName}' was found in {Path.Combine(ConfigDirectory.Resolve(), EndpointStore.FileName)}.");
                }
            }

            if (selected == null)
            {
                selected = endpoints.FirstOrDefault((EndpointConfig e) => e.IsDefault);
            }

            if (selected == null && endpoints.Count > 0)
            {
                selected = endpoints[0];
            }

            if (selected == null)
            {
                selected = new EndpointConfig
                {
                    Name = "ollama-local",
                    AdapterType = AdapterTypeEnum.Ollama,
                    BaseUrl = "http://localhost:11434", // check-source: allow-localhost (the 2.x fallback, matching the seed)
                    Model = "qwen2.5-coder:7b",
                    Headers = new Dictionary<string, string>()
                };
            }

            if (!string.IsNullOrWhiteSpace(cliModel))
            {
                selected.Model = cliModel!;
            }

            if (!string.IsNullOrWhiteSpace(cliBaseUrl))
            {
                selected.BaseUrl = cliBaseUrl!;
            }

            if (!string.IsNullOrWhiteSpace(cliAdapterType))
            {
                if (AdapterTypeEnumConverter.TryParse(cliAdapterType, out AdapterTypeEnum parsedAdapter))
                {
                    if (parsedAdapter == AdapterTypeEnum.XAi && selected.AdapterType != parsedAdapter && string.IsNullOrWhiteSpace(cliBaseUrl))
                    {
                        selected.BaseUrl = "https://api.x.ai/v1";
                    }
                    selected.AdapterType = parsedAdapter;
                }
            }

            if (cliTemperature.HasValue)
            {
                selected.Temperature = cliTemperature.Value;
            }

            if (cliMaxTokens.HasValue)
            {
                selected.MaxTokens = cliMaxTokens.Value;
            }

            // PolyPrompt's discrete cloud provider has a fixed native API root.
            if (selected.AdapterType == AdapterTypeEnum.OllamaCloud)
            {
                selected.BaseUrl = "https://ollama.com";
            }

            if (selected.AdapterType == AdapterTypeEnum.XAi && string.IsNullOrWhiteSpace(selected.BaseUrl))
            {
                selected.BaseUrl = "https://api.x.ai/v1";
            }

            // Expand environment variables in all header values
            List<string> headerKeys = new List<string>(selected.Headers.Keys);
            foreach (string key in headerKeys)
            {
                selected.Headers[key] = EnvironmentReferenceExpander.Expand(selected.Headers[key]);
            }

            if (selected.Quirks == null)
            {
                selected.Quirks = Defaults.QuirksForAdapter(selected.AdapterType);
            }

            return selected;
        }

        #endregion
    }
}
