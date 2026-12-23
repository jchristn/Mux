namespace Mux.Core.Runs
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Channels;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Interaction;
    using Mux.Core.Jobs;
    using Mux.Core.Tasks;

    /// <summary>
    /// A first-class, addressable agent run. Holds the run's linked cancellation source (so an external cancel
    /// request and a client disconnect both stop it), its live status and counters, its pending tool-call
    /// approvals, and an event fan-out with a bounded replay ring buffer so subscribers (a Server-Sent Events
    /// response, WebSocket clients) can attach mid-run and observe the full ordered stream.
    ///
    /// <para>The fan-out carries <b>serialized canonical envelope frames</b> (the same shape
    /// <c>mux print --output-format jsonl</c> emits). A run driven in the same process feeds it typed events
    /// via <see cref="ApplyEvent"/> (which also updates live state); a run driven in another process feeds it
    /// pre-serialized frames via <see cref="ApplyEnvelope"/>. Subscribers cannot tell the two apart.</para>
    ///
    /// <para>Thread safety: all members are safe to call concurrently.</para>
    /// </summary>
    public sealed class RunHandle : IDisposable
    {
        #region Private-Members

        private static readonly JsonSerializerOptions _FrameJsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        private readonly string _RunId;
        private readonly string _SessionId;
        private readonly CancellationTokenSource _LinkedCts;
        private readonly object _Sync = new object();
        private readonly List<string> _Ring = new List<string>();
        private readonly List<Channel<string>> _Subscribers = new List<Channel<string>>();
        private readonly ConcurrentDictionary<string, TaskCompletionSource<AskUserResponse>> _Questions =
            new ConcurrentDictionary<string, TaskCompletionSource<AskUserResponse>>(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, PendingQuestion> _QuestionDetails =
            new ConcurrentDictionary<string, PendingQuestion>(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, TaskCompletionSource<string>> _Approvals =
            new ConcurrentDictionary<string, TaskCompletionSource<string>>();

        private string _EndpointName = string.Empty;
        private string _Model = string.Empty;
        private RunStatusEnum _Status = RunStatusEnum.Running;
        private string? _CurrentToolName;
        private string? _LastError;
        private IReadOnlyList<AgentTask> _Tasks = new List<AgentTask>();
        private int _TotalTaskCount;
        private int _CompletedTaskCount;
        private int _IterationsCompleted;
        private int _ToolCallCount;
        private int _ErrorCount;
        private int _InputTokens;
        private int _OutputTokens;
        private int _TotalTokens;
        private int _FinalEstimatedTokens;
        private DateTime? _CompletedUtc;
        private int _MaxBufferedEvents = 512;
        private int _SubscriberQueueCapacity = 1024;
        private bool _Completed;
        private bool _CompletedFired;
        private bool _Disposed;

        #endregion

        #region Public-Events

        /// <summary>
        /// Raised exactly once when the run reaches a terminal state (from an applied <c>run_completed</c>
        /// event, an <see cref="ApplyEnvelope"/> terminal frame, or <see cref="MarkTerminal"/>). The registry
        /// uses this to broadcast a "conversations changed" notification so every surface can refresh its list.
        /// Handlers must not throw.
        /// </summary>
        public event Action? Completed;

        /// <summary>
        /// Raised when the run starts waiting on a tool-call approval, with the tool call id and tool name.
        /// The Mux Cloud tunnel uses it to push an approval notification. Handlers must not throw.
        /// </summary>
        public event Action<RunHandle, string, string>? ApprovalRequested;

        #endregion

        #region Public-Members

        /// <summary>The run correlation identifier.</summary>
        public string RunId => _RunId;

        /// <summary>The persisted session identifier this run belongs to (may be empty).</summary>
        public string SessionId => _SessionId;

        /// <summary>The endpoint name the run executes against.</summary>
        public string EndpointName
        {
            get => _EndpointName;
            set => _EndpointName = value ?? string.Empty;
        }

        /// <summary>The model the run executes against.</summary>
        public string Model
        {
            get => _Model;
            set => _Model = value ?? string.Empty;
        }

        /// <summary>Number of tool-call approvals the run is currently waiting on.</summary>
        public int PendingApprovalCount => _Approvals.Count;

        /// <summary>The number of <c>ask_user</c> questions waiting for an answer.</summary>
        public int PendingQuestionCount => _Questions.Count;

        /// <summary>
        /// The <c>ask_user</c> questions waiting for an answer, oldest first: each one's id, text, kind, and options.
        /// A snapshot; never null.
        /// </summary>
        public IReadOnlyList<PendingQuestion> PendingQuestions
        {
            get
            {
                List<PendingQuestion> list = new List<PendingQuestion>(_QuestionDetails.Values);
                list.Sort((PendingQuestion a, PendingQuestion b) => a.RegisteredUtc.CompareTo(b.RegisteredUtc));
                return list;
            }
        }

        /// <summary>The current lifecycle status.</summary>
        public RunStatusEnum Status
        {
            get { lock (_Sync) { return _Status; } }
            set { lock (_Sync) { _Status = value; } }
        }

        /// <summary>The tool currently executing, or null when none is in flight.</summary>
        public string? CurrentToolName
        {
            get { lock (_Sync) { return _CurrentToolName; } }
        }

        /// <summary>The most recent error message observed during the run, or null.</summary>
        public string? LastError
        {
            get { lock (_Sync) { return _LastError; } }
        }

        /// <summary>The latest task-plan snapshot for the run (empty when the run has no plan).</summary>
        public IReadOnlyList<AgentTask> Tasks
        {
            get { lock (_Sync) { return _Tasks; } }
        }

        /// <summary>Total tasks in the latest task-plan snapshot.</summary>
        public int TotalTaskCount { get { lock (_Sync) { return _TotalTaskCount; } } }

        /// <summary>Completed tasks in the latest task-plan snapshot.</summary>
        public int CompletedTaskCount { get { lock (_Sync) { return _CompletedTaskCount; } } }

        /// <summary>Iterations completed (set on run completion).</summary>
        public int IterationsCompleted { get { lock (_Sync) { return _IterationsCompleted; } } }

        /// <summary>Tool calls handled (set on run completion).</summary>
        public int ToolCallCount { get { lock (_Sync) { return _ToolCallCount; } } }

        /// <summary>Error events observed during the run.</summary>
        public int ErrorCount { get { lock (_Sync) { return _ErrorCount; } } }

        /// <summary>Provider-reported input tokens (set on run completion).</summary>
        public int InputTokens { get { lock (_Sync) { return _InputTokens; } } }

        /// <summary>Provider-reported output tokens (set on run completion).</summary>
        public int OutputTokens { get { lock (_Sync) { return _OutputTokens; } } }

        /// <summary>Provider-reported total tokens (set on run completion).</summary>
        public int TotalTokens { get { lock (_Sync) { return _TotalTokens; } } }

        /// <summary>Estimated final context tokens (set on run completion).</summary>
        public int FinalEstimatedTokens { get { lock (_Sync) { return _FinalEstimatedTokens; } } }

        /// <summary>When the run started (UTC).</summary>
        public DateTime StartedUtc { get; }

        /// <summary>When the run reached a terminal status (UTC), or null while running.</summary>
        public DateTime? CompletedUtc { get { lock (_Sync) { return _CompletedUtc; } } }

        /// <summary>Whether the run has reached a terminal status.</summary>
        public bool IsTerminal { get { lock (_Sync) { return _Completed; } } }

        /// <summary>
        /// The run's steering inbox, set by the process that drives the run in this process. Null for a run
        /// mirrored from another process (a terminal or desktop run published to this hub), which cannot be
        /// steered from here. The driver closes it when the run ends.
        /// </summary>
        public SteeringInbox? Steering { get; set; }

        /// <summary>
        /// Maximum number of frames retained for replay to late subscribers. Minimum 1. Default 512.
        /// </summary>
        public int MaxBufferedEvents
        {
            get => _MaxBufferedEvents;
            set => _MaxBufferedEvents = value < 1 ? 1 : value;
        }

        /// <summary>
        /// Bounded per-subscriber queue capacity. When a subscriber cannot keep up, the oldest queued frame is
        /// dropped rather than stalling the run. Minimum 1. Default 1024.
        /// </summary>
        public int SubscriberQueueCapacity
        {
            get => _SubscriberQueueCapacity;
            set => _SubscriberQueueCapacity = value < 1 ? 1 : value;
        }

        /// <summary>The run's cancellation token (fires on explicit cancel or client disconnect).</summary>
        public CancellationToken Token => _LinkedCts.Token;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate a run handle.
        /// </summary>
        /// <param name="runId">Run correlation id. Must not be null.</param>
        /// <param name="sessionId">Persisted session id, or empty.</param>
        /// <param name="endpointName">Endpoint the run targets.</param>
        /// <param name="model">Model the run targets.</param>
        /// <param name="externalToken">A token (typically the HTTP request token) linked into the run's own
        /// cancellation source so a client disconnect also cancels the run.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="runId"/> is null.</exception>
        public RunHandle(string runId, string sessionId, string endpointName, string model, CancellationToken externalToken)
        {
            _RunId = runId ?? throw new ArgumentNullException(nameof(runId));
            _SessionId = sessionId ?? string.Empty;
            _EndpointName = endpointName ?? string.Empty;
            _Model = model ?? string.Empty;
            _LinkedCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
            StartedUtc = DateTime.UtcNow;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Requests cancellation of the run. Idempotent; a no-op once the run is terminal or disposed.
        /// </summary>
        /// <returns>True when cancellation was newly requested; false when the run was already terminal,
        /// already canceled, or disposed.</returns>
        public bool Cancel()
        {
            lock (_Sync)
            {
                if (_Disposed || _Completed || _LinkedCts.IsCancellationRequested)
                {
                    return false;
                }
            }

            try
            {
                _LinkedCts.Cancel();
                return true;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        /// <summary>
        /// Registers a pending approval for a tool call and returns the completion source the run awaits.
        /// </summary>
        /// <param name="toolCallId">The proposed tool call id. Must not be null or empty.</param>
        /// <returns>A completion source resolved by <see cref="ResolveApproval"/> with the decision.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="toolCallId"/> is null or empty.</exception>
        public TaskCompletionSource<string> RegisterApproval(string toolCallId)
        {
            return RegisterApproval(toolCallId, string.Empty, string.Empty, 0);
        }

        /// <summary>
        /// Registers a pending approval for a tool call, fans an <c>approval_requested</c> frame out to every
        /// subscriber (and into the replay ring, so a client that subscribes while the run waits still sees the
        /// prompt), and returns the completion source the run awaits.
        /// </summary>
        /// <param name="toolCallId">The proposed tool call id. Must not be null or empty.</param>
        /// <param name="toolName">The tool name, for display.</param>
        /// <param name="arguments">The tool call arguments (raw JSON text), for display.</param>
        /// <param name="toolAutoApproveSeconds">The client-side auto-approve countdown in seconds (0 for none).</param>
        /// <param name="matchedRule">The approval rule that asked for this prompt, for display; null when none did.</param>
        /// <returns>A completion source resolved by <see cref="ResolveApproval"/> with the decision.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="toolCallId"/> is null or empty.</exception>
        public TaskCompletionSource<string> RegisterApproval(string toolCallId, string toolName, string arguments, int toolAutoApproveSeconds, string? matchedRule = null)
        {
            if (string.IsNullOrEmpty(toolCallId)) throw new ArgumentException("Tool call id is required.", nameof(toolCallId));

            TaskCompletionSource<string> source = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _Approvals[toolCallId] = source;
            Status = RunStatusEnum.AwaitingApproval;
            FanOut(BuildApprovalFrame("approval_requested", toolCallId, toolName, arguments, toolAutoApproveSeconds, null, matchedRule), false);
            RaiseApprovalRequested(toolCallId, toolName);
            return source;
        }

        /// <summary>
        /// Resolves a pending tool-call approval with a decision ("y", "always", or "n").
        /// </summary>
        /// <param name="toolCallId">The proposed tool call id.</param>
        /// <param name="decision">The decision verdict.</param>
        /// <returns>True when a pending approval was found and resolved; otherwise false.</returns>
        public bool ResolveApproval(string toolCallId, string decision)
        {
            if (string.IsNullOrEmpty(toolCallId)) return false;

            if (_Approvals.TryRemove(toolCallId, out TaskCompletionSource<string>? source))
            {
                string verdict = decision ?? "n";
                if (_Approvals.IsEmpty && _Questions.IsEmpty)
                {
                    Status = RunStatusEnum.Running;
                }

                bool resolved = source.TrySetResult(verdict);
                if (resolved)
                {
                    FanOut(BuildApprovalFrame("approval_resolved", toolCallId, null, null, 0, verdict), false);
                }

                return resolved;
            }

            return false;
        }

        /// <summary>
        /// Registers a pending <c>ask_user</c> question, fans an <c>ask_user</c> frame out to every subscriber (and into
        /// the replay ring, so a client that subscribes while the run waits still sees it), raises
        /// <see cref="ApprovalRequested"/> with the tool name <c>ask_user</c> so push notifications fire, and returns
        /// the completion source the run awaits. The run's status reads <see cref="RunStatusEnum.AwaitingApproval"/>
        /// while any question or approval is pending.
        /// </summary>
        /// <param name="questionId">A unique id for the question. Must not be null or empty.</param>
        /// <param name="request">The question and its options. Must not be null.</param>
        /// <param name="timeoutSeconds">How long the run waits before treating the question as unanswered (0 for none), for display.</param>
        /// <returns>A completion source resolved by <see cref="ResolveQuestion"/> with the answer.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="questionId"/> is null or empty.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is null.</exception>
        public TaskCompletionSource<AskUserResponse> RegisterQuestion(string questionId, AskUserRequest request, int timeoutSeconds)
        {
            if (string.IsNullOrEmpty(questionId)) throw new ArgumentException("Question id is required.", nameof(questionId));
            if (request == null) throw new ArgumentNullException(nameof(request));

            TaskCompletionSource<AskUserResponse> source = new TaskCompletionSource<AskUserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            _QuestionDetails[questionId] = new PendingQuestion(questionId, request, DateTime.UtcNow);
            _Questions[questionId] = source;
            Status = RunStatusEnum.AwaitingApproval;
            FanOut(BuildQuestionFrame(questionId, request, timeoutSeconds), false);
            RaiseApprovalRequested(questionId, InteractionToolProvider.AskUserToolName);
            return source;
        }

        /// <summary>
        /// Resolves a pending <c>ask_user</c> question with an answer (or a dismissal) and fans an
        /// <c>ask_user_resolved</c> frame out to subscribers.
        /// </summary>
        /// <param name="questionId">The question id.</param>
        /// <param name="response">The answer. Null dismisses the question.</param>
        /// <returns>True when a pending question was found and resolved; otherwise false.</returns>
        public bool ResolveQuestion(string questionId, AskUserResponse? response)
        {
            if (string.IsNullOrEmpty(questionId)) return false;

            if (_Questions.TryRemove(questionId, out TaskCompletionSource<AskUserResponse>? source))
            {
                _QuestionDetails.TryRemove(questionId, out _);
                AskUserResponse answer = response ?? AskUserResponse.Dismiss();
                if (_Approvals.IsEmpty && _Questions.IsEmpty)
                {
                    Status = RunStatusEnum.Running;
                }

                bool resolved = source.TrySetResult(answer);
                if (resolved)
                {
                    Dictionary<string, object?> payload = FrameHeader("ask_user_resolved");
                    payload["questionId"] = questionId;
                    payload["dismissed"] = answer.Dismissed || (answer.Selected.Count == 0 && string.IsNullOrWhiteSpace(answer.OtherText));
                    FanOut(JsonSerializer.Serialize(payload, _FrameJsonOptions), false);
                }

                return resolved;
            }

            return false;
        }

        /// <summary>
        /// Atomically captures the current replay buffer and registers a live subscriber channel. Send the
        /// returned frames, then read the channel for subsequent frames.
        /// </summary>
        /// <returns>A subscription carrying the replay snapshot and the live reader.</returns>
        public RunSubscription Subscribe()
        {
            Channel<string> channel = System.Threading.Channels.Channel.CreateBounded<string>(
                new BoundedChannelOptions(_SubscriberQueueCapacity)
                {
                    FullMode = BoundedChannelFullMode.DropOldest,
                    SingleReader = true,
                    SingleWriter = false
                });

            lock (_Sync)
            {
                List<string> replay = new List<string>(_Ring);
                if (_Completed)
                {
                    channel.Writer.TryComplete();
                }
                else
                {
                    _Subscribers.Add(channel);
                }

                return new RunSubscription(replay, channel);
            }
        }

        /// <summary>
        /// Removes a subscriber and completes its channel. Safe to call more than once.
        /// </summary>
        /// <param name="subscription">The subscription to remove. Null is ignored.</param>
        public void Unsubscribe(RunSubscription? subscription)
        {
            if (subscription == null) return;

            lock (_Sync)
            {
                _Subscribers.Remove(subscription.Channel);
            }

            subscription.Channel.Writer.TryComplete();
        }

        /// <summary>
        /// Applies an in-process agent event to the run's live state (status, counters, current tool, task
        /// plan), then serializes it to a canonical envelope frame and fans it out to all subscribers.
        /// Terminal events (<see cref="RunCompletedEvent"/>) mark the run complete and close subscriber
        /// channels.
        /// </summary>
        /// <param name="agentEvent">The event to apply. Null is ignored.</param>
        public void ApplyEvent(AgentEvent? agentEvent)
        {
            if (agentEvent == null) return;

            bool terminal = false;
            lock (_Sync)
            {
                switch (agentEvent)
                {
                    case ToolCallProposedEvent proposed:
                        _CurrentToolName = proposed.ToolCall?.Name;
                        break;
                    case ToolCallCompletedEvent _:
                        _CurrentToolName = null;
                        break;
                    case ErrorEvent error:
                        _LastError = error.Message;
                        _ErrorCount++;
                        break;
                    case TaskPlanUpdatedEvent plan:
                        _Tasks = new List<AgentTask>(plan.Tasks);
                        _TotalTaskCount = plan.TotalCount;
                        _CompletedTaskCount = plan.CompletedCount;
                        break;
                    case RunCompletedEvent completed:
                        _IterationsCompleted = completed.IterationsCompleted;
                        _ToolCallCount = completed.ToolCallCount;
                        _ErrorCount = completed.ErrorCount;
                        _InputTokens = completed.InputTokens;
                        _OutputTokens = completed.OutputTokens;
                        _TotalTokens = completed.TotalTokens;
                        _FinalEstimatedTokens = completed.FinalEstimatedTokens;
                        _Status = MapStatus(completed.Status);
                        terminal = true;
                        break;
                }
            }

            FanOut(AgentEventSerializer.ToEnvelopeLine(agentEvent), terminal);
        }

        /// <summary>
        /// Applies a pre-serialized canonical envelope frame produced elsewhere (a run driven in another
        /// process and published to this hub). Updates minimal live state from the frame and fans it out to
        /// subscribers verbatim. A <c>run_completed</c> frame marks the run terminal.
        /// </summary>
        /// <param name="frame">A serialized canonical envelope (a single JSON object). Null/blank is ignored.</param>
        public void ApplyEnvelope(string? frame)
        {
            if (string.IsNullOrWhiteSpace(frame)) return;

            bool terminal = false;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(frame!);
                JsonElement root = doc.RootElement;
                string eventType = root.TryGetProperty("eventType", out JsonElement t) ? (t.GetString() ?? string.Empty) : string.Empty;
                lock (_Sync)
                {
                    if (eventType == "error" && root.TryGetProperty("message", out JsonElement m))
                    {
                        _LastError = m.GetString();
                        _ErrorCount++;
                    }
                    else if (eventType == "run_completed")
                    {
                        if (root.TryGetProperty("status", out JsonElement s))
                        {
                            _Status = MapStatus(s.GetString() ?? string.Empty);
                        }
                        terminal = true;
                    }
                }
            }
            catch (JsonException)
            {
                // Relay a malformed frame verbatim; it just won't update typed state.
            }

            FanOut(frame!, terminal);
        }

        /// <summary>
        /// Marks the run terminal with the given status when no <see cref="RunCompletedEvent"/> was observed
        /// (for example a cancellation). Completes subscriber channels. Idempotent.
        /// </summary>
        /// <param name="status">The terminal status to record.</param>
        public void MarkTerminal(RunStatusEnum status)
        {
            List<Channel<string>> targets;
            bool fireCompleted = false;

            lock (_Sync)
            {
                if (_Completed) return;
                _Status = status;
                _CompletedUtc = DateTime.UtcNow;
                _Completed = true;
                if (!_CompletedFired) { _CompletedFired = true; fireCompleted = true; }
                targets = new List<Channel<string>>(_Subscribers);
                _Subscribers.Clear();
            }

            foreach (Channel<string> channel in targets)
            {
                channel.Writer.TryComplete();
            }

            if (fireCompleted)
            {
                RaiseCompleted();
            }
        }

        /// <summary>
        /// Releases the run's cancellation source and completes any remaining subscriber channels.
        /// </summary>
        public void Dispose()
        {
            List<Channel<string>> targets;
            lock (_Sync)
            {
                if (_Disposed) return;
                _Disposed = true;
                targets = new List<Channel<string>>(_Subscribers);
                _Subscribers.Clear();
            }

            foreach (Channel<string> channel in targets)
            {
                channel.Writer.TryComplete();
            }

            try { _LinkedCts.Dispose(); } catch (ObjectDisposedException) { }
        }

        #endregion

        #region Private-Methods

        private void FanOut(string frame, bool terminal)
        {
            List<Channel<string>> targets;
            bool fireCompleted = false;
            lock (_Sync)
            {
                _Ring.Add(frame);
                while (_Ring.Count > _MaxBufferedEvents)
                {
                    _Ring.RemoveAt(0);
                }

                if (terminal)
                {
                    _CompletedUtc = DateTime.UtcNow;
                    _Completed = true;
                    if (!_CompletedFired) { _CompletedFired = true; fireCompleted = true; }
                }

                targets = new List<Channel<string>>(_Subscribers);
                if (terminal)
                {
                    _Subscribers.Clear();
                }
            }

            foreach (Channel<string> channel in targets)
            {
                channel.Writer.TryWrite(frame);
                if (terminal)
                {
                    channel.Writer.TryComplete();
                }
            }

            if (fireCompleted)
            {
                RaiseCompleted();
            }
        }

        private void RaiseApprovalRequested(string toolCallId, string toolName)
        {
            try { ApprovalRequested?.Invoke(this, toolCallId, toolName ?? string.Empty); }
            catch (Exception) { /* a listener must never break the run */ }
        }

        private Dictionary<string, object?> FrameHeader(string eventType)
        {
            return new Dictionary<string, object?>
            {
                ["contractVersion"] = AgentEventSerializer.ContractVersion,
                ["eventType"] = eventType,
                ["timestampUtc"] = DateTime.UtcNow,
                ["runId"] = _RunId,
                ["sessionId"] = _SessionId
            };
        }

        private string BuildQuestionFrame(string questionId, AskUserRequest request, int timeoutSeconds)
        {
            Dictionary<string, object?> payload = FrameHeader("ask_user");
            payload["questionId"] = questionId;
            payload["question"] = request.Question;
            payload["kind"] = request.KindName;
            List<Dictionary<string, string>> options = new List<Dictionary<string, string>>();
            foreach (AskUserOption option in request.Options)
            {
                options.Add(new Dictionary<string, string> { ["label"] = option.Label, ["description"] = option.Description });
            }

            payload["options"] = options;
            payload["multiSelect"] = request.MultiSelect;
            payload["allowOther"] = true;
            payload["allowSkip"] = true;
            payload["timeoutSeconds"] = timeoutSeconds < 0 ? 0 : timeoutSeconds;
            return JsonSerializer.Serialize(payload, _FrameJsonOptions);
        }

        private string BuildApprovalFrame(string eventType, string toolCallId, string? toolName, string? arguments, int seconds, string? decision, string? matchedRule = null)
        {
            Dictionary<string, object?> payload = FrameHeader(eventType);
            payload["toolCallId"] = toolCallId;

            if (decision == null)
            {
                payload["toolName"] = toolName ?? string.Empty;
                payload["arguments"] = arguments ?? string.Empty;
                payload["toolAutoApproveSeconds"] = seconds < 0 ? 0 : seconds;
                payload["suggestedPattern"] = Mux.Core.Approvals.Rules.ApprovalPatternSuggester.Suggest(toolName, arguments, null);
                payload["matchedRule"] = matchedRule;
            }
            else
            {
                payload["decision"] = decision;
            }

            return JsonSerializer.Serialize(payload, _FrameJsonOptions);
        }

        private void RaiseCompleted()
        {
            try { Completed?.Invoke(); }
            catch (Exception) { /* a listener must never break the run */ }
        }

        private static RunStatusEnum MapStatus(string status)
        {
            string normalized = (status ?? string.Empty).ToLowerInvariant();
            if (normalized.Contains("cancel"))
            {
                return RunStatusEnum.Canceled;
            }

            if (normalized.StartsWith("completed", StringComparison.Ordinal) || normalized.Length == 0)
            {
                return RunStatusEnum.Completed;
            }

            return RunStatusEnum.Failed;
        }

        #endregion
    }
}
