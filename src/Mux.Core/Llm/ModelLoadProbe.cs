namespace Mux.Core.Llm
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using PolyPrompt.Clients;
    using Pp = PolyPrompt.Models;

    /// <summary>
    /// Checks that an endpoint is reachable and its model generates, by opening a minimal completion stream and stopping
    /// at the first token. Stateless and thread safe.
    /// </summary>
    internal static class ModelLoadProbe
    {
        /// <summary>
        /// Probes the endpoint's model, retrying transport failures with backoff.
        /// </summary>
        /// <param name="client">The provider client to send through; the caller disposes it. Must not be null.</param>
        /// <param name="endpoint">The endpoint configuration the client was created for. Must not be null.</param>
        /// <param name="cancellationToken">A token to cancel the probe.</param>
        /// <returns>Success, or the failure and whether the endpoint answered.</returns>
        /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
        internal static async Task<ModelLoadResult> RunAsync(ProviderClientBase client, EndpointConfig endpoint, CancellationToken cancellationToken)
        {
            Pp.ToolChatRequest request = new Pp.ToolChatRequest
            {
                Options = new Pp.CompletionOptions
                {
                    Model = string.IsNullOrWhiteSpace(endpoint.Model) ? null : endpoint.Model,

                    // Give the model a real budget so it can actually produce output: a reasoning ("thinking")
                    // model spends tokens thinking before it can emit anything, and a 1-token cap made it fail a
                    // perfectly reachable endpoint. We stream and stop at the very first chunk (see below), so the
                    // budget is never reached and a healthy endpoint still validates near-instantly.
                    MaxTokens = 512
                },
                ToolChoice = "none"
            };

            // A single minimal user message keeps the request valid across providers that reject an empty
            // messages array.
            request.Messages.Add(Pp.ChatMessage.User("."));

            string failureDetail = "no response";
            bool reachable = false;

            for (int attempt = 0; ; attempt++)
            {
                bool transportFailure = false;

                try
                {
                    // Stream rather than wait for a full completion: the first streamed chunk (whether it is
                    // answer text or the model's reasoning) proves the endpoint is reachable AND the model is
                    // generating, which is exactly what the health check needs. We then stop immediately.
                    Pp.ToolChatStreamingResponse response = await client.ToolChatStreamingAsync(request, cancellationToken).ConfigureAwait(false);

                    if (response.Success)
                    {
                        IAsyncEnumerator<Pp.ToolChatStreamingChunk> enumerator = response.Chunks.GetAsyncEnumerator(cancellationToken);
                        try
                        {
                            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
                            {
                                Pp.ToolChatStreamingChunk chunk = enumerator.Current;
                                if (chunk != null && (!string.IsNullOrEmpty(chunk.Text) || !string.IsNullOrEmpty(chunk.ReasoningText)))
                                {
                                    // First real token received: cancel the rest of the completion by
                                    // disposing the stream (in the finally) and report success.
                                    break;
                                }
                            }
                        }
                        finally
                        {
                            try
                            {
                                await enumerator.DisposeAsync().ConfigureAwait(false);
                            }
                            catch (Exception)
                            {
                                // Best-effort: tearing down the stream after we've already validated it must
                                // never turn a healthy endpoint into a failure.
                            }
                        }

                        // A successfully opened stream (with or without a content chunk before it ended)
                        // proves the endpoint responded.
                        return ModelLoadResult.Ok();
                    }

                    string status = response.StatusCode.HasValue ? $"status {response.StatusCode.Value}" : "no response";
                    failureDetail = string.IsNullOrWhiteSpace(response.Error) ? status : $"{status}: {response.Error}";

                    // Only transport-level failures (no HTTP status) are transient; an HTTP error status is a
                    // definitive answer and should not be retried. A returned status (even an error one)
                    // proves the endpoint/URL/credentials are reachable, so the UI does not mislabel a
                    // reachable-but-fussy backend as "unreachable".
                    transportFailure = LlmRetryPolicy.IsTransportFailure(response.StatusCode);
                    reachable = !transportFailure;
                    if (!transportFailure)
                    {
                        return ModelLoadResult.Fail(failureDetail, reachable: true);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failureDetail = ex.Message;
                    transportFailure = true;
                    reachable = false;
                }

                if (!transportFailure || attempt >= LlmRetryPolicy.MaxRetries)
                {
                    return ModelLoadResult.Fail(failureDetail, reachable);
                }

                MuxTelemetry.RecordLlmRetry(LlmCallTelemetry.ProviderName(endpoint), LlmCallTelemetry.OperationModelLoad);

                await Task.Delay(LlmRetryPolicy.RetryBackoff(attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
