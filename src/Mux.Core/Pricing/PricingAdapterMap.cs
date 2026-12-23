namespace Mux.Core.Pricing
{
    using Mux.Core.Enums;

    /// <summary>
    /// Maps an endpoint's adapter to the upstream provider that bills its usage, as pricing providers name it, so a model
    /// priced by several providers (Claude on Anthropic and on Vertex, Gemini on the Gemini API and on Vertex) is priced
    /// at the rates of the API the endpoint actually calls.
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class PricingAdapterMap
    {
        #region Public-Methods

        /// <summary>
        /// The upstream provider for an adapter.
        /// </summary>
        /// <param name="adapter">The adapter, or null.</param>
        /// <returns><c>openai</c>, <c>anthropic</c>, <c>google</c>, <c>google-vertex</c>, or <c>xai</c>; null for local and generic adapters (Ollama, vLLM, OpenAI-compatible, Bedrock), which use the preference order.</returns>
        public static string? UpstreamFor(AdapterTypeEnum? adapter)
        {
            switch (adapter)
            {
                case AdapterTypeEnum.OpenAi:
                case AdapterTypeEnum.AzureOpenAi:
                    return "openai";
                case AdapterTypeEnum.Anthropic:
                    return "anthropic";
                case AdapterTypeEnum.Gemini:
                    return "google";
                case AdapterTypeEnum.Vertex:
                    return "google-vertex";
                case AdapterTypeEnum.XAi:
                    return "xai";
                default:
                    return null;
            }
        }

        #endregion
    }
}
