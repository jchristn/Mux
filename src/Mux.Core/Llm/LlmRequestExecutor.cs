namespace Mux.Core.Llm
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using PolyPrompt.Clients;
    using Pp = PolyPrompt.Models;

    /// <summary>
    /// Sends tool-chat requests to one endpoint, retrying transport failures with backoff and recovering from the
    /// generation failures Ollama reports before a stream opens. Does not own the provider client. Not thread safe.
    /// </summary>
    internal sealed class LlmRequestExecutor
    {
        #region Private-Members

        private readonly ProviderClientBase _Client;
        private readonly EndpointConfig _Endpoint;
        private Action<int, int, string>? _OnRetry = null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="LlmRequestExecutor"/> class.
        /// </summary>
        /// <param name="client">The provider client to send through; the caller disposes it. Must not be null.</param>
        /// <param name="endpoint">The endpoint configuration the client was created for. Must not be null.</param>
        internal LlmRequestExecutor(ProviderClientBase client, EndpointConfig endpoint)
        {
            _Client = client;
            _Endpoint = endpoint;
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// Optional callback invoked on each retry attempt. Parameters: attempt number, max retries, error message.
        /// </summary>
        internal Action<int, int, string>? OnRetry
        {
            get => _OnRetry;
            set => _OnRetry = value;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Sends a non-streaming request.
        /// </summary>
        /// <param name="request">The request. Recovery may append a system message to it. Must not be null.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>The last response, successful or not.</returns>
        internal async Task<Pp.ToolChatResponse> SendAsync(Pp.ToolChatRequest request, CancellationToken cancellationToken)
        {
            Pp.ToolChatResponse response;
            int recoveryAttempts = 0;
            int attempt = 0;
            while (true)
            {
                response = await _Client.ToolChatAsync(request, cancellationToken).ConfigureAwait(false);

                if (!response.Success && TryRecoverGeneration(request, response.StatusCode, response.Error, ref recoveryAttempts, LlmCallTelemetry.OperationChat))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    continue;
                }

                // Other than recognized generation failures above, retry only transport failures
                // (connection refused, reset, DNS, TLS), surfaced without an HTTP status.
                if (response.Success || !LlmRetryPolicy.IsTransportFailure(response.StatusCode) || attempt >= LlmRetryPolicy.MaxRetries)
                {
                    break;
                }

                MuxTelemetry.RecordLlmRetry(LlmCallTelemetry.ProviderName(_Endpoint), LlmCallTelemetry.OperationChat);
                _OnRetry?.Invoke(attempt + 1, LlmRetryPolicy.MaxRetries, string.IsNullOrEmpty(response.Error) ? "connection error" : response.Error);
                await Task.Delay(LlmRetryPolicy.RetryBackoff(attempt++), cancellationToken).ConfigureAwait(false);
            }

            return response;
        }

        /// <summary>
        /// Opens a completion stream. When the model rejects tool definitions, sends the request once more without them.
        /// </summary>
        /// <param name="request">The request. Recovery and the retry without tools modify it. Must not be null.</param>
        /// <param name="tools">The tool definitions the request was built from. Must not be null.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>The provider's response, successful or not, or the connection error.</returns>
        internal async Task<LlmStreamOpening> OpenStreamAsync(Pp.ToolChatRequest request, List<ToolDefinition> tools, CancellationToken cancellationToken)
        {
            Pp.ToolChatStreamingResponse? response = null;
            ErrorEvent? startupError = null;
            int recoveryAttempts = 0;
            int attempt = 0;

            while (true)
            {
                bool retry = false;
                string? failureMessage = null;

                try
                {
                    response = await _Client.ToolChatStreamingAsync(request, cancellationToken).ConfigureAwait(false);

                    if (!response.Success && TryRecoverGeneration(request, response.StatusCode, response.Error, ref recoveryAttempts, LlmCallTelemetry.OperationChatStream))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        continue;
                    }

                    // PolyPrompt surfaces transport-level failures (connection refused, DNS, TLS) as an
                    // unsuccessful response with no HTTP status rather than throwing. Treat those like the
                    // exceptions the old client retried on.
                    if (!response.Success && IsNetworkFailure(response))
                    {
                        failureMessage = string.IsNullOrEmpty(response.Error) ? "connection error" : response.Error;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failureMessage = ex.Message;
                }

                if (failureMessage != null)
                {
                    if (attempt < LlmRetryPolicy.MaxRetries)
                    {
                        MuxTelemetry.RecordLlmRetry(LlmCallTelemetry.ProviderName(_Endpoint), LlmCallTelemetry.OperationChatStream);
                        _OnRetry?.Invoke(attempt + 1, LlmRetryPolicy.MaxRetries, failureMessage);
                        retry = true;
                    }
                    else
                    {
                        startupError = new ErrorEvent
                        {
                            Code = "llm_connection_error",
                            Message = $"Failed to connect to {_Endpoint.BaseUrl}: {failureMessage}"
                        };
                    }
                }

                if (!retry)
                {
                    break;
                }

                // Space retries apart so a transient connection failure has time to clear; immediate
                // back-to-back attempts would all fail against the same brief condition.
                await Task.Delay(LlmRetryPolicy.RetryBackoff(attempt++), cancellationToken).ConfigureAwait(false);
            }

            if (startupError != null)
            {
                return new LlmStreamOpening { Error = startupError };
            }

            // HTTP-level failures surface as an unsuccessful response rather than an exception. When the
            // model rejects tool definitions, retry once without tools to preserve prior behavior.
            if (!response!.Success
                && tools.Count > 0
                && (response.Error ?? string.Empty).Contains("does not support tools", StringComparison.OrdinalIgnoreCase))
            {
                request.Tools.Clear();
                request.ToolChoice = "none";

                ErrorEvent? retryError = null;
                try
                {
                    response = await _Client.ToolChatStreamingAsync(request, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    retryError = new ErrorEvent
                    {
                        Code = "llm_connection_error",
                        Message = $"Retry without tools failed to {_Endpoint.BaseUrl}: {ex.Message}"
                    };
                }

                if (retryError != null)
                {
                    return new LlmStreamOpening { Error = retryError };
                }
            }

            return new LlmStreamOpening { Response = response };
        }

        /// <summary>
        /// A hint to append to the error of a request the openai adapter could not route. Since mux 1.8 that adapter
        /// speaks the OpenAI Responses API. A 404 or 405 from a server that only implements Chat Completions is the
        /// likeliest misconfiguration, so the hint names the mux setting that fixes it.
        /// </summary>
        /// <param name="status">The response's HTTP status, or null.</param>
        /// <returns>The hint with a leading space, or an empty string when it does not apply.</returns>
        internal string AdapterHint(int? status)
        {
            if (_Endpoint.AdapterType != AdapterTypeEnum.OpenAi || (status != 404 && status != 405)) return string.Empty;
            return $" Endpoint '{_Endpoint.Name}' uses the openai adapter, which speaks the OpenAI Responses API; if this server only supports Chat Completions, set its adapter to openai-compatible.";
        }

        #endregion

        #region Private-Methods

        // Recovery happens only before a stream opens: no text or tool calls from a failed
        // attempt have escaped, and the caller's conversation is never mutated.
        private bool TryRecoverGeneration(Pp.ToolChatRequest request, int? status, string? error, ref int attempts, string operation)
        {
            if ((_Endpoint.AdapterType != AdapterTypeEnum.Ollama && _Endpoint.AdapterType != AdapterTypeEnum.OllamaCloud) || !(_Endpoint.Quirks?.EnableMalformedToolCallRecovery ?? true)
                || status != 500 || attempts >= 2 || string.IsNullOrEmpty(error)) return false;
            bool malformed = error.Contains("error parsing tool call", StringComparison.OrdinalIgnoreCase);
            bool repeating = error.Contains("token repeat limit reached", StringComparison.OrdinalIgnoreCase);
            if (!malformed && !repeating) return false;
            attempts++;
            // Do not echo arbitrary backend text (which may contain secrets) into the prompt.
            request.Messages.Add(Pp.ChatMessage.System(malformed
                ? "Your last tool call had invalid JSON arguments. Re-issue the intended tool call with valid JSON matching the tool schema."
                : "Your last response reached the token repetition limit. Stop repeating and continue the task concisely."));
            MuxTelemetry.RecordLlmRetry(LlmCallTelemetry.ProviderName(_Endpoint), operation, malformed ? "malformed_tool_call" : "token_repeat_limit");
            _OnRetry?.Invoke(attempts, 2, malformed ? "malformed tool call" : "token repeat limit");
            return true;
        }

        private static bool IsNetworkFailure(Pp.ToolChatStreamingResponse response)
        {
            // A transport-level failure carries no HTTP status; an HTTP error status (4xx/5xx) does.
            return LlmRetryPolicy.IsTransportFailure(response.StatusCode);
        }

        #endregion
    }
}
