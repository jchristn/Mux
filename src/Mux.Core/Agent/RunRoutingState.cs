namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Llm;
    using Mux.Core.Models;

    /// <summary>
    /// The per-run state behind routing and spend caps in the agent loop: which endpoint (and model client) the next
    /// call uses, which rule chose it, what the run has spent, and the token usage of clients the run switched away
    /// from. With no routing runtime on the options it does nothing and the run uses its own endpoint throughout.
    /// <para>Thread safety: not thread-safe; one instance per run, used from the run's loop.</para>
    /// </summary>
    internal sealed class RunRoutingState : IDisposable
    {
        #region Private-Members

        private readonly AgentLoopOptions _Options;
        private readonly RoutingRuntime? _Runtime;
        private readonly LlmUsage _RetiredUsage = new LlmUsage();
        private readonly List<LlmClient> _Retired = new List<LlmClient>();
        private LlmClient _Client;
        private EndpointConfig _ActiveEndpoint;
        private string? _RuleLabel = null;
        private bool _Announced = false;
        private bool _Switched = false;

        #endregion

        #region Internal-Members

        /// <summary>The client for the next call.</summary>
        internal LlmClient Client => _Client;

        /// <summary>The endpoint the current client calls.</summary>
        internal EndpointConfig ActiveEndpoint => _ActiveEndpoint;

        /// <summary>The label of the rule that chose the current endpoint, or null when routing is off.</summary>
        internal string? RuleLabel => _RuleLabel;

        /// <summary>True when the run moved to another endpoint at least once.</summary>
        internal bool Switched => _Switched;

        /// <summary>The run's spend tracker and caps.</summary>
        internal SpendCapGuard Spend { get; }

        /// <summary>Token usage across every client the run used.</summary>
        internal LlmUsage CumulativeUsage
        {
            get
            {
                LlmUsage total = new LlmUsage();
                total.Add(_RetiredUsage);
                total.Add(_Client.CumulativeUsage);
                return total;
            }
        }

        #endregion

        #region Constructors-and-Factories

        internal RunRoutingState(AgentLoopOptions options, LlmClient initialClient)
        {
            _Options = options;
            _Runtime = options.Routing;
            _Client = initialClient;
            _ActiveEndpoint = options.Endpoint;
            Spend = new SpendCapGuard(_Runtime?.Limits, _Runtime?.DailySpend, options.Pricing ?? _Runtime?.Pricing);
        }

        #endregion

        #region Internal-Methods

        /// <summary>Read today's earlier spend when a cap or rule needs it.</summary>
        internal Task InitializeAsync(CancellationToken token)
        {
            return _Runtime == null ? Task.CompletedTask : Spend.InitializeAsync(token);
        }

        /// <summary>
        /// Route the next main call, switching clients when the endpoint changes.
        /// </summary>
        /// <param name="conversation">The conversation; provider state is dropped when the adapter changes.</param>
        /// <param name="contextPercent">Measures context use; called only when a rule needs it.</param>
        /// <returns>A notice when the endpoint (or the first routed endpoint) is chosen; otherwise null.</returns>
        internal RouteSelectedEvent? BeforeCall(List<ConversationMessage> conversation, Func<double?> contextPercent)
        {
            if (_Runtime == null || !_Runtime.Router.Enabled) return null;
            RoutingContext context = new RoutingContext
            {
                CallKind = RoutingCallKinds.Main,
                PlanMode = _Options.PlanMode,
                Subagent = _Options.SubagentName,
                SpendTodayUsd = Spend.TodayUsd,
                ContextPercent = _Runtime.Router.UsesContextPercent ? contextPercent() : null
            };

            RoutingDecision decision = _Runtime.Router.Route(context, _Options.Endpoint);
            string? warning = decision.Warning;
            LlmClient? next = null;
            if (!IsActive(decision.Endpoint))
            {
                try
                {
                    next = new LlmClient(decision.Endpoint, _Options.IgnoreCertErrors);
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException || ex is NotSupportedException)
                {
                    // An endpoint that cannot be used (a missing key, a bad URL) never stops the run: stay put.
                    warning = "Routing rule '" + decision.RuleLabel + "' chose endpoint '" + decision.Endpoint.Name + "', which cannot be used (" + ex.Message + "); staying on '" + _ActiveEndpoint.Name + "'.";
                    decision = new RoutingDecision(_ActiveEndpoint, decision.ProfileName, decision.RuleIndex, decision.RuleLabel, true, warning);
                }
            }

            bool endpointChanged = next != null;
            bool ruleChanged = !String.Equals(decision.RuleLabel, _RuleLabel, StringComparison.Ordinal);
            _RuleLabel = decision.RuleLabel;
            if (next != null) SwitchTo(decision.Endpoint, next, conversation);
            if (_Announced && !endpointChanged && !ruleChanged) return null;
            _Announced = true;
            return new RouteSelectedEvent
            {
                Profile = decision.ProfileName ?? string.Empty,
                Rule = decision.RuleLabel,
                EndpointName = decision.Endpoint.Name,
                Model = decision.Endpoint.Model,
                CallKind = RoutingCallKinds.Main,
                Warning = warning
            };
        }

        /// <summary>
        /// The endpoint for a side call (compaction) the loop makes itself.
        /// </summary>
        internal EndpointConfig SideCallEndpoint(string callKind)
        {
            if (_Runtime == null || !_Runtime.Router.Enabled) return _ActiveEndpoint;
            return _Runtime.RouteSideCall(callKind, _ActiveEndpoint, _Options.PlanMode, _Options.SubagentName).Endpoint;
        }

        /// <summary>
        /// Add a finished call's cost.
        /// </summary>
        /// <param name="call">The call's metrics, or null when no call completed.</param>
        /// <returns>A spend status event, or null.</returns>
        internal SpendStatusEvent? AfterCall(LlmCallMetrics? call)
        {
            if (call == null || _Runtime == null) return null;
            string model = String.IsNullOrEmpty(call.Model) ? _ActiveEndpoint.Model : call.Model!;
            return Spend.RecordCall(model, call.Usage);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            foreach (LlmClient client in _Retired) client.Dispose();
            _Retired.Clear();
        }

        #endregion

        #region Private-Methods

        private bool IsActive(EndpointConfig endpoint)
        {
            return String.Equals(endpoint.Name, _ActiveEndpoint.Name, StringComparison.OrdinalIgnoreCase)
                && String.Equals(endpoint.Model, _ActiveEndpoint.Model, StringComparison.Ordinal);
        }

        private void SwitchTo(EndpointConfig endpoint, LlmClient next, List<ConversationMessage> conversation)
        {
            if (endpoint.AdapterType != _ActiveEndpoint.AdapterType)
            {
                // Provider state (a response id, encrypted reasoning) only means something to the adapter that wrote it.
                foreach (ConversationMessage message in conversation) message.ProviderState = null;
            }

            _RetiredUsage.Add(_Client.CumulativeUsage);
            _Retired.Add(_Client);
            next.OnRetry = _Options.OnRetry;
            _Client = next;
            _ActiveEndpoint = endpoint;
            _Switched = true;
        }

        #endregion
    }
}
