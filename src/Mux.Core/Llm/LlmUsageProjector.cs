namespace Mux.Core.Llm
{
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Pp = PolyPrompt.Models;

    /// <summary>
    /// Projects a PolyPrompt streaming response onto mux's token usage and call metrics. Stateless and thread safe.
    /// </summary>
    internal static class LlmUsageProjector
    {
        /// <summary>
        /// Reads the response's token usage, normalized to one cached-token convention across providers.
        /// </summary>
        /// <param name="endpoint">The endpoint that answered. Must not be null.</param>
        /// <param name="response">The streaming response, after its stream ended. Must not be null.</param>
        /// <returns>The usage. Counts the provider did not report are zero.</returns>
        internal static LlmUsage ProjectUsage(EndpointConfig endpoint, Pp.ToolChatStreamingResponse response)
        {
            Pp.TokenUsage? usage = response.Usage;
            int promptReported = usage?.PromptTokens ?? 0;
            int output = usage?.CompletionTokens ?? 0;
            int cacheRead = usage?.CachedPromptTokens ?? 0;
            int cacheCreate = usage?.CacheCreationTokens ?? 0;
            int reasoning = usage?.ReasoningTokens ?? 0;

            // Normalize cached-token semantics to a single convention: mux's InputTokens is always the FULL
            // input count and CachedTokens is the cache-read subset of it. PolyPrompt reports cache buckets
            // provider-native (per its CACHED_TOKENS.md Option A): OpenAI/Gemini fold cached reads into
            // PromptTokens, whereas Anthropic/Bedrock report them as additional. Add the additional buckets
            // for the latter so token totals and cost are consistent across providers. Cache-creation tokens
            // fall into the (uncached) input bucket and bill at the input rate; the cache-read bucket bills at
            // the cached rate. Reasoning tokens are already counted inside CompletionTokens for billing and
            // are surfaced separately for display only.
            bool cachedIsAdditional = endpoint.AdapterType == AdapterTypeEnum.Anthropic
                || endpoint.AdapterType == AdapterTypeEnum.Bedrock;
            int input = cachedIsAdditional ? promptReported + cacheRead + cacheCreate : promptReported;
            int total = input + output;

            return new LlmUsage
            {
                InputTokens = input,
                OutputTokens = output,
                CachedTokens = cacheRead,
                ReasoningTokens = reasoning,
                TotalTokens = total
            };
        }

        /// <summary>
        /// Reads the response's timings, model, and finish reason, and derives its generation throughput.
        /// </summary>
        /// <param name="record">The call's usage, from <see cref="ProjectUsage"/>. Must not be null.</param>
        /// <param name="response">The streaming response, after its stream ended. Must not be null.</param>
        /// <returns>The metrics. Timings the provider did not report are null.</returns>
        internal static LlmCallMetrics ProjectMetrics(LlmUsage record, Pp.ToolChatStreamingResponse response)
        {
            long? streamingMs = ComputeStreamingMs(response);

            // Generation throughput = output tokens over the streaming window (first token to last token).
            // We compute it here rather than using the SDK's OverallTokensPerSecond, which divides prompt +
            // output tokens by the whole runtime (including time-to-first-token); for a large prompt answered
            // quickly that reads as many hundreds of tok/s, far above the real token-generation rate. When
            // the streaming window is unknown (e.g. a non-streamed response) throughput is left unreported.
            double? tokensPerSecond = (streamingMs.HasValue && streamingMs.Value > 0 && record.OutputTokens > 0)
                ? record.OutputTokens / (streamingMs.Value / 1000.0)
                : (double?)null;

            return new LlmCallMetrics
            {
                Usage = record,
                TimeToFirstTokenMs = response.TimeToFirstTokenMs >= 0 ? response.TimeToFirstTokenMs : (long?)null,
                StreamingMs = streamingMs,
                TotalMs = response.OverallRuntimeMs >= 0 ? response.OverallRuntimeMs : (long?)null,
                TokensPerSecond = tokensPerSecond,
                FinishReason = string.IsNullOrEmpty(response.FinishReason) ? null : response.FinishReason,
                Model = string.IsNullOrEmpty(response.Model) ? null : response.Model,
                AppliedReasoningEffort = string.IsNullOrEmpty(response.AppliedReasoningEffort) ? null : response.AppliedReasoningEffort,
                Success = response.Success
            };
        }

        private static long? ComputeStreamingMs(Pp.ToolChatStreamingResponse response)
        {
            // Streaming duration is first-token to last-token. Both timings use -1 as the "unreported"
            // sentinel; only compute when both are present and ordered.
            if (response.TimeToFirstTokenMs < 0 || response.TimeToLastTokenMs < 0)
            {
                return null;
            }

            long delta = response.TimeToLastTokenMs - response.TimeToFirstTokenMs;
            return delta >= 0 ? delta : (long?)null;
        }
    }
}
