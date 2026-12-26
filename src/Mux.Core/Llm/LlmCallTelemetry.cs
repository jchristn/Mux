namespace Mux.Core.Llm
{
    using System;
    using System.Diagnostics;
    using Mux.Core.Models;
    using Mux.Core.Observability;

    /// <summary>
    /// The trace span and metrics recorded for one LLM call. Stateless and thread safe.
    /// </summary>
    internal static class LlmCallTelemetry
    {
        /// <summary>The operation label of a non-streaming completion.</summary>
        internal const string OperationChat = "chat";

        /// <summary>The operation label of a streaming completion.</summary>
        internal const string OperationChatStream = "chat_stream";

        /// <summary>The operation label of a model-load probe.</summary>
        internal const string OperationModelLoad = "model_load";

        /// <summary>
        /// The provider label of an endpoint: its adapter type in lower case.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration. Must not be null.</param>
        /// <returns>The label.</returns>
        internal static string ProviderName(EndpointConfig endpoint)
        {
            return endpoint.AdapterType.ToString().ToLowerInvariant();
        }

        /// <summary>
        /// Starts the client span of a call and tags it with the endpoint.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration. Must not be null.</param>
        /// <param name="operation">The operation label.</param>
        /// <returns>The span, or null when nothing listens for it.</returns>
        internal static Activity? StartLlmActivity(EndpointConfig endpoint, string operation)
        {
            Activity? activity = MuxTelemetry.StartActivity("llm " + operation, ActivityKind.Client);
            if (activity == null) return null;

            MuxTelemetry.SetTag(activity, MuxTelemetryNames.LabelLlmOperation, operation);
            MuxTelemetry.SetTag(activity, MuxTelemetryNames.LabelProvider, ProviderName(endpoint));
            MuxTelemetry.SetTag(activity, MuxTelemetryNames.AttrRequestModel, endpoint.Model);
            MuxTelemetry.SetTag(activity, MuxTelemetryNames.AttrEndpointName, endpoint.Name);
            if (Uri.TryCreate(endpoint.BaseUrl, UriKind.Absolute, out Uri? uri))
            {
                MuxTelemetry.SetTag(activity, MuxTelemetryNames.AttrServerAddress, uri.Host);
            }

            return activity;
        }

        /// <summary>
        /// Records the token and time-to-first-token metrics of a finished streaming call, and tags its span with them.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration. Must not be null.</param>
        /// <param name="activity">The call's span, or null.</param>
        /// <param name="call">The call's metrics. Must not be null.</param>
        internal static void RecordCallTelemetry(EndpointConfig endpoint, Activity? activity, LlmCallMetrics call)
        {
            string provider = ProviderName(endpoint);
            if (call.TimeToFirstTokenMs.HasValue)
            {
                MuxTelemetry.RecordTimeToFirstToken(provider, call.TimeToFirstTokenMs.Value / 1000.0);
            }

            MuxTelemetry.RecordTokens(provider, "input", call.Usage.InputTokens);
            MuxTelemetry.RecordTokens(provider, "output", call.Usage.OutputTokens);
            MuxTelemetry.RecordTokens(provider, "cached", call.Usage.CachedTokens);
            MuxTelemetry.RecordTokens(provider, "reasoning", call.Usage.ReasoningTokens);

            MuxTelemetry.SetTag(activity, MuxTelemetryNames.AttrInputTokens, call.Usage.InputTokens);
            MuxTelemetry.SetTag(activity, MuxTelemetryNames.AttrOutputTokens, call.Usage.OutputTokens);
            MuxTelemetry.SetTag(activity, MuxTelemetryNames.AttrResponseModel, call.Model);
            MuxTelemetry.SetTag(activity, MuxTelemetryNames.AttrFinishReasons, call.FinishReason);
            MuxTelemetry.SetTag(activity, "polyprompt.reasoning.effort", call.AppliedReasoningEffort);
            if (call.TimeToFirstTokenMs.HasValue)
            {
                MuxTelemetry.SetTag(activity, "mux.llm.time_to_first_token_ms", call.TimeToFirstTokenMs.Value);
            }
        }
    }
}
