namespace Mux.Core.Llm
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Net;
    using System.Net.Http;
    using System.Runtime.CompilerServices;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Settings;
    using Mux.Core.Utility;
    using PolyPrompt.Clients;
    using Pp = PolyPrompt.Models;

    /// <summary>
    /// Drives LLM calls through the PolyPrompt library. Maps mux conversation messages and tool
    /// definitions onto PolyPrompt's provider-normalized streaming tool-chat API and projects the
    /// resulting text deltas and assembled tool calls back onto mux <see cref="AgentEvent"/> values.
    /// A mux-owned <see cref="HttpClient"/> is injected into the PolyPrompt client so transport options
    /// such as TLS certificate bypass and per-endpoint headers are honored.
    /// </summary>
    public class LlmClient : IDisposable
    {
        #region Private-Members

        private readonly HttpClient _HttpClient;
        private readonly ProviderClientBase _Client;
        private readonly EndpointConfig _Endpoint;
        private readonly LlmUsage _CumulativeUsage = new LlmUsage();
        private readonly LlmRequestExecutor _Executor;
        private LlmUsage? _LastUsage = null;
        private LlmCallMetrics? _LastCall = null;
        private bool _Disposed = false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="LlmClient"/> class.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration to use for LLM requests.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is null.</exception>
        public LlmClient(EndpointConfig endpoint)
            : this(endpoint, false)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="LlmClient"/> class.
        /// </summary>
        /// <param name="endpoint">The endpoint configuration to use for LLM requests.</param>
        /// <param name="ignoreCertErrors">True to bypass TLS certificate validation.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is null.</exception>
        public LlmClient(EndpointConfig endpoint, bool ignoreCertErrors)
        {
            _Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));

            // A mux-owned transport carries certificate policy and per-endpoint headers. Streaming
            // responses stay open for minutes, so the transport timeout is disabled and per-request
            // timeouts are enforced by PolyPrompt via TimeoutMs.
            //
            // For the OpenAI-family HTTP adapters the endpoint's auth placement decides where the API key
            // goes: a bearer header (handed to the PolyPrompt client below), a caller-named header (applied to
            // the transport by EndpointTransportAuth), or a caller-named query-string parameter (appended by a
            // delegating handler installed here). Native adapters carry a fixed scheme and are unaffected.
            DelegatingHandler? authHandler = EndpointTransportAuth.BuildQueryStringAuthHandler(_Endpoint);
            _HttpClient = MuxHttpClientFactory.Create(ignoreCertErrors, authHandler);
            _HttpClient.Timeout = Timeout.InfiniteTimeSpan;
            EndpointTransportAuth.ApplyEndpointHeaders(_Endpoint, _HttpClient);

            _Client = ProviderClientFactory.Create(_Endpoint, _HttpClient);
            _Executor = new LlmRequestExecutor(_Client, _Endpoint);
        }

        #endregion

        #region Public-Members

        /// <summary>Opaque continuation state from the last fully completed stream; never display as thinking.</summary>
        public JsonElement? LastProviderState { get; private set; }

        /// <summary>
        /// The endpoint configuration used by this client.
        /// </summary>
        public EndpointConfig Endpoint
        {
            get => _Endpoint;
        }

        /// <summary>
        /// Optional callback invoked on each retry attempt. Parameters: attempt number, max retries, error message.
        /// </summary>
        public Action<int, int, string>? OnRetry
        {
            get => _Executor.OnRetry;
            set => _Executor.OnRetry = value;
        }

        /// <summary>
        /// Provider-reported token usage for the most recent streaming call, or null when none was reported.
        /// </summary>
        public LlmUsage? LastUsage
        {
            get => _LastUsage;
        }

        /// <summary>
        /// Performance metrics (token usage plus time-to-first-token, streaming time, total runtime, and
        /// throughput) for the most recent streaming call, or null when no streaming call has completed.
        /// Populated from the provider response; timing fields are null when the provider did not report
        /// them. Read by callers that persist usage telemetry.
        /// </summary>
        public LlmCallMetrics? LastCall
        {
            get => _LastCall;
        }

        /// <summary>
        /// Provider-reported token usage accumulated across every streaming call made by this client.
        /// </summary>
        public LlmUsage CumulativeUsage
        {
            get => _CumulativeUsage;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Sends a non-streaming chat completion request and returns the normalized response.
        /// </summary>
        /// <param name="messages">The conversation messages to send.</param>
        /// <param name="tools">The tool definitions available to the model.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>The normalized assistant response as a <see cref="ConversationMessage"/>.</returns>
        /// <exception cref="HttpRequestException">Thrown when the backend returns an error status code.</exception>
        public async Task<ConversationMessage> SendAsync(
            List<ConversationMessage> messages,
            List<ToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            if (messages == null) throw new ArgumentNullException(nameof(messages));
            if (tools == null) throw new ArgumentNullException(nameof(tools));

            Activity? activity = LlmCallTelemetry.StartLlmActivity(_Endpoint, LlmCallTelemetry.OperationChat);
            long startTimestamp = Stopwatch.GetTimestamp();
            string outcome = MuxTelemetryNames.OutcomeSuccess;
            try
            {
                ConversationMessage message = await SendCoreAsync(messages, tools, cancellationToken).ConfigureAwait(false);
                MuxTelemetry.SetOk(activity);
                return message;
            }
            catch (OperationCanceledException)
            {
                outcome = MuxTelemetryNames.OutcomeCancelled;
                MuxTelemetry.SetError(activity, outcome, "request cancelled");
                throw;
            }
            catch (HttpRequestException ex)
            {
                outcome = ex.StatusCode.HasValue ? "llm_error" : "llm_connection_error";
                MuxTelemetry.RecordException(activity, ex);
                if (ex.StatusCode.HasValue) MuxTelemetry.SetTag(activity, "http.response.status_code", (int)ex.StatusCode.Value);
                throw;
            }
            catch (Exception ex)
            {
                outcome = MuxTelemetryNames.OutcomeError;
                MuxTelemetry.RecordException(activity, ex);
                throw;
            }
            finally
            {
                MuxTelemetry.RecordLlmRequest(LlmCallTelemetry.ProviderName(_Endpoint), LlmCallTelemetry.OperationChat, outcome, MuxTelemetry.SecondsSince(startTimestamp));
                MuxTelemetry.Stop(activity);
            }
        }

        /// <summary>
        /// Attempts to load (and thereby validate) the configured model by issuing a minimal streaming
        /// completion request and stopping at the first streamed token. Streaming with a real token budget,
        /// rather than a near-zero non-streaming request, means a reasoning ("thinking") model, which spends
        /// tokens thinking before it can emit an answer, still validates: its first reasoning or answer chunk
        /// is enough to confirm the endpoint is reachable and the model is generating, at which point the rest
        /// of the completion is cancelled. For providers that lazily load models (such as Ollama) this warms
        /// the model; for hosted providers it confirms the model name, base URL, and credentials are usable.
        /// The request uses the same transport and adapter as real turns. Never throws for backend/transport
        /// errors; those are returned as a failure result, with <see cref="ModelLoadResult.Reachable"/>
        /// distinguishing an endpoint that answered (even with an error) from one that could not be reached.
        /// </summary>
        /// <param name="cancellationToken">A token to cancel the probe.</param>
        /// <returns>A <see cref="ModelLoadResult"/> describing success or the failure details.</returns>
        public async Task<ModelLoadResult> LoadModelAsync(CancellationToken cancellationToken)
        {
            Activity? activity = LlmCallTelemetry.StartLlmActivity(_Endpoint, LlmCallTelemetry.OperationModelLoad);
            long startTimestamp = Stopwatch.GetTimestamp();
            string outcome = MuxTelemetryNames.OutcomeError;
            try
            {
                ModelLoadResult result = await ModelLoadProbe.RunAsync(_Client, _Endpoint, cancellationToken).ConfigureAwait(false);
                if (result.Success)
                {
                    outcome = MuxTelemetryNames.OutcomeSuccess;
                    MuxTelemetry.SetOk(activity);
                }
                else
                {
                    outcome = result.Reachable ? "llm_error" : "llm_connection_error";
                    MuxTelemetry.SetError(activity, outcome, result.Error);
                }

                return result;
            }
            catch (OperationCanceledException)
            {
                outcome = MuxTelemetryNames.OutcomeCancelled;
                MuxTelemetry.SetError(activity, outcome, "probe cancelled");
                throw;
            }
            catch (Exception ex)
            {
                MuxTelemetry.RecordException(activity, ex);
                throw;
            }
            finally
            {
                MuxTelemetry.RecordLlmRequest(LlmCallTelemetry.ProviderName(_Endpoint), LlmCallTelemetry.OperationModelLoad, outcome, MuxTelemetry.SecondsSince(startTimestamp));
                MuxTelemetry.Stop(activity);
            }
        }

        /// <summary>
        /// Creates a short-lived client for <paramref name="endpoint"/>, attempts to load its model, and
        /// disposes the client. A convenience for callers (such as the shell) that only need a one-shot
        /// model-load probe on an endpoint switch.
        /// </summary>
        /// <param name="endpoint">The endpoint whose model should be loaded/validated.</param>
        /// <param name="ignoreCertErrors">True to bypass TLS certificate validation.</param>
        /// <param name="cancellationToken">A token to cancel the probe.</param>
        /// <returns>A <see cref="ModelLoadResult"/> describing success or the failure details.</returns>
        public static async Task<ModelLoadResult> LoadModelAsync(EndpointConfig endpoint, bool ignoreCertErrors, CancellationToken cancellationToken)
        {
            if (endpoint == null)
            {
                return ModelLoadResult.Fail("no endpoint");
            }

            using LlmClient client = new LlmClient(endpoint, ignoreCertErrors);
            return await client.LoadModelAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends a streaming chat completion request and yields agent events as they arrive. Assistant
        /// text is yielded as it streams; assembled tool calls are yielded after the stream completes.
        /// </summary>
        /// <param name="messages">The conversation messages to send.</param>
        /// <param name="tools">The tool definitions available to the model.</param>
        /// <param name="cancellationToken">A token to cancel the streaming operation.</param>
        /// <returns>An async sequence of <see cref="AgentEvent"/> instances.</returns>
        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            List<ConversationMessage> messages,
            List<ToolDefinition> tools,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            LastProviderState = null;
            if (messages == null) throw new ArgumentNullException(nameof(messages));
            if (tools == null) throw new ArgumentNullException(nameof(tools));

            // Telemetry wrapper: a client span plus request, time-to-first-token, and token metrics. The span
            // is re-established as Activity.Current before each inner step so the HttpClient call (and its W3C
            // traceparent header) is parented to it.
            Activity? activity = LlmCallTelemetry.StartLlmActivity(_Endpoint, LlmCallTelemetry.OperationChatStream);
            long startTimestamp = Stopwatch.GetTimestamp();
            string outcome = MuxTelemetryNames.OutcomeAbandoned;
            LlmCallMetrics? previousCall = _LastCall;
            IAsyncEnumerator<AgentEvent> inner = StreamCoreAsync(messages, tools, cancellationToken).GetAsyncEnumerator(cancellationToken);

            try
            {
                while (true)
                {
                    if (activity != null) Activity.Current = activity;

                    bool moved;
                    try
                    {
                        moved = await inner.MoveNextAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        outcome = MuxTelemetryNames.OutcomeCancelled;
                        MuxTelemetry.SetError(activity, outcome, "stream cancelled");
                        throw;
                    }
                    catch (Exception ex)
                    {
                        outcome = MuxTelemetryNames.OutcomeError;
                        MuxTelemetry.RecordException(activity, ex);
                        throw;
                    }

                    if (!moved)
                    {
                        if (string.Equals(outcome, MuxTelemetryNames.OutcomeAbandoned, StringComparison.Ordinal))
                        {
                            outcome = MuxTelemetryNames.OutcomeSuccess;
                        }

                        break;
                    }

                    AgentEvent agentEvent = inner.Current;
                    if (agentEvent is ErrorEvent errorEvent)
                    {
                        outcome = errorEvent.Code;
                        MuxTelemetry.SetError(activity, errorEvent.Code, errorEvent.Message);
                    }

                    yield return agentEvent;
                }
            }
            finally
            {
                try { await inner.DisposeAsync().ConfigureAwait(false); } catch (Exception) { }

                if (string.Equals(outcome, MuxTelemetryNames.OutcomeAbandoned, StringComparison.Ordinal)
                    && cancellationToken.IsCancellationRequested)
                {
                    outcome = MuxTelemetryNames.OutcomeCancelled;
                }

                LlmCallMetrics? call = _LastCall;
                if (call != null && !ReferenceEquals(call, previousCall))
                {
                    LlmCallTelemetry.RecordCallTelemetry(_Endpoint, activity, call);
                }

                if (string.Equals(outcome, MuxTelemetryNames.OutcomeSuccess, StringComparison.Ordinal)) MuxTelemetry.SetOk(activity);
                MuxTelemetry.RecordLlmRequest(LlmCallTelemetry.ProviderName(_Endpoint), LlmCallTelemetry.OperationChatStream, outcome, MuxTelemetry.SecondsSince(startTimestamp));
                MuxTelemetry.Stop(activity);
            }
        }

        /// <summary>
        /// Releases the resources used by this <see cref="LlmClient"/> instance.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Lists the model ids the endpoint's provider advertises, through the provider's own model API. Used by
        /// <see cref="EndpointModelLister"/> for the native adapters (openai, anthropic, gemini, bedrock,
        /// azure-openai).
        /// </summary>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>The model ids, sorted ordinally and de-duplicated.</returns>
        /// <exception cref="NotSupportedException">The provider has no model-listing API.</exception>
        /// <exception cref="HttpRequestException">The provider rejected the listing request.</exception>
        internal async Task<List<string>> ListModelIdsAsync(CancellationToken cancellationToken)
        {
            if (!_Client.Supports(Pp.Capability.Models))
            {
                throw new NotSupportedException($"{_Client.ProviderName} does not provide a model-listing API; use the provider's model catalog for model identifiers.");
            }

            SettingsLoader.ValidateEnvironmentReferences(_Endpoint);
            _Client.ClearCallDetails();
            SortedSet<string> ids = new SortedSet<string>(StringComparer.Ordinal);
            await foreach (Pp.ModelInformation model in _Client.ListModelsAsync(cancellationToken).ConfigureAwait(false))
            {
                if (!string.IsNullOrWhiteSpace(model.Name)) ids.Add(model.Name);
            }

            // PolyPrompt ends the listing quietly on an HTTP failure; recover the status from the call details so
            // callers can still tell an auth error from an empty catalog.
            if (ids.Count == 0)
            {
                foreach (Pp.CallDetail call in _Client.CallDetails)
                {
                    if (!call.Success && call.StatusCode.HasValue && call.StatusCode.Value >= 400)
                    {
                        throw new HttpRequestException(
                            $"Model listing at {call.Url} failed with status {call.StatusCode.Value}.",
                            null,
                            (HttpStatusCode)call.StatusCode.Value);
                    }
                }
            }

            return new List<string>(ids);
        }

        #endregion

        #region Private-Methods

        /// <summary>
        /// Releases the unmanaged resources and optionally the managed resources.
        /// </summary>
        /// <param name="disposing">True to release both managed and unmanaged resources.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_Disposed)
            {
                if (disposing)
                {
                    // The PolyPrompt client does not own the injected transport, so dispose it explicitly.
                    _Client?.Dispose();
                    _HttpClient?.Dispose();
                }

                _Disposed = true;
            }
        }

        private async Task<ConversationMessage> SendCoreAsync(
            List<ConversationMessage> messages,
            List<ToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            // Never send an unexpanded ${VAR} as a credential: fail naming the unset variable instead.
            SettingsLoader.ValidateEnvironmentReferences(_Endpoint);

            Pp.ToolChatRequest request = LlmRequestMapper.BuildRequest(_Endpoint, messages, tools);
            Pp.ToolChatResponse response = await _Executor.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (!response.Success)
            {
                throw new HttpRequestException(
                    $"LLM request to {_Endpoint.BaseUrl} failed with status {response.StatusCode}: {response.Error}{_Executor.AdapterHint(response.StatusCode)}",
                    null,
                    response.StatusCode.HasValue ? (HttpStatusCode)response.StatusCode.Value : null);
            }

            return new ConversationMessage
            {
                Role = RoleEnum.Assistant,
                Content = string.IsNullOrEmpty(response.Text) ? null : response.Text,
                ToolCalls = LlmRequestMapper.MapToolCallsToMux(response.ToolCalls),
                ProviderState = response.ProviderState?.Clone()
            };
        }

        private async IAsyncEnumerable<AgentEvent> StreamCoreAsync(
            List<ConversationMessage> messages,
            List<ToolDefinition> tools,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            // Never send an unexpanded ${VAR} as a credential: report the unset variable instead.
            UnresolvedEnvironmentReferenceException? unresolved = null;
            try
            {
                SettingsLoader.ValidateEnvironmentReferences(_Endpoint);
            }
            catch (UnresolvedEnvironmentReferenceException ex)
            {
                unresolved = ex;
            }

            if (unresolved != null)
            {
                yield return new ErrorEvent
                {
                    Code = UnresolvedEnvironmentReferenceException.ErrorCode,
                    Message = unresolved.Message
                };
                yield break;
            }

            Pp.ToolChatRequest request = LlmRequestMapper.BuildRequest(_Endpoint, messages, tools);

            LlmStreamOpening opening = await _Executor.OpenStreamAsync(request, tools, cancellationToken).ConfigureAwait(false);
            if (opening.Error != null)
            {
                yield return opening.Error;
                yield break;
            }

            Pp.ToolChatStreamingResponse? response = opening.Response;
            if (!response!.Success)
            {
                yield return new ErrorEvent
                {
                    Code = "llm_error",
                    Message = $"LLM request to {_Endpoint.BaseUrl} failed with status {response.StatusCode}: {response.Error}{_Executor.AdapterHint(response.StatusCode)}"
                };
                yield break;
            }

            IAsyncEnumerator<Pp.ToolChatStreamingChunk> enumerator = response.Chunks.GetAsyncEnumerator(cancellationToken);
            try
            {
                while (true)
                {
                    Pp.ToolChatStreamingChunk? chunk = null;
                    ErrorEvent? streamError = null;
                    bool moved = false;

                    try
                    {
                        moved = await enumerator.MoveNextAsync().ConfigureAwait(false);
                        if (moved)
                        {
                            chunk = enumerator.Current;
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        streamError = new ErrorEvent
                        {
                            Code = "llm_stream_error",
                            Message = $"Failed to read response stream from {_Endpoint.BaseUrl}: {ex.Message}"
                        };
                    }

                    if (streamError != null)
                    {
                        yield return streamError;
                        yield break;
                    }

                    if (!moved)
                    {
                        break;
                    }

                    // Reasoning ("thinking") is surfaced only when the endpoint opts in, and always as a
                    // separate event; it is never merged into the assistant text or the conversation
                    // history. Emit it before the answer text so the display reads thinking-then-answer.
                    if (chunk != null && _Endpoint.ShowThinking && !string.IsNullOrEmpty(chunk.ReasoningText))
                    {
                        yield return new AssistantThinkingEvent { Text = chunk.ReasoningText };
                    }

                    if (chunk != null && !string.IsNullOrEmpty(chunk.Text))
                    {
                        yield return new AssistantTextEvent { Text = chunk.Text };
                    }
                }
            }
            finally
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }

            RecordUsage(response);

            // Native Responses streams can fail after opening. Never execute incomplete tool calls.
            if (!response.Success)
            {
                yield return new ErrorEvent { Code = "llm_error", Message = response.Error ?? "The provider stream did not complete." };
                yield break;
            }
            LastProviderState = response.ProviderState?.Clone();

            if (response.ToolCalls != null)
            {
                foreach (Pp.ToolCall call in response.ToolCalls)
                {
                    yield return new ToolCallProposedEvent
                    {
                        ToolCall = new ToolCall
                        {
                            Id = call.Id ?? string.Empty,
                            Name = call.Name,
                            Arguments = call.ArgumentsJson,
                            ThoughtSignature = call.ThoughtSignature
                        }
                    };
                }
            }
        }

        private void RecordUsage(Pp.ToolChatStreamingResponse response)
        {
            LlmUsage record = LlmUsageProjector.ProjectUsage(_Endpoint, response);
            _LastUsage = record;
            _CumulativeUsage.Add(record);
            _LastCall = LlmUsageProjector.ProjectMetrics(record, response);
        }

        #endregion
    }
}
