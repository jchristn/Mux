namespace Mux.Core.Endpoints.Routing
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Models;

    /// <summary>
    /// Picks the endpoint for each model call from a routing profile: the rules are checked in order, the first whose
    /// conditions all hold wins, and with no match (or no profile) the run's own endpoint is used. A matched rule whose
    /// endpoint is not configured falls back to the run's own endpoint with a warning, so a typo never stops a run.
    /// <para>Thread safety: safe to call concurrently; the profile is copied at construction.</para>
    /// </summary>
    public sealed class EndpointRouter
    {
        #region Private-Members

        private readonly RoutingProfile? _Profile;
        private readonly Func<string, EndpointConfig?> _ResolveEndpoint;

        #endregion

        #region Public-Members

        /// <summary>The active profile's name, or null when routing is off.</summary>
        public string? ProfileName => _Profile?.Name;

        /// <summary>True when a profile with at least one rule is active.</summary>
        public bool Enabled => _Profile != null && _Profile.Rules.Count > 0;

        /// <summary>True when some rule has a context condition, so callers should measure context use.</summary>
        public bool UsesContextPercent { get; }

        /// <summary>A copy of the active profile, or null.</summary>
        public RoutingProfile? Profile => _Profile?.Clone();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="profile">The active profile, or null for no routing. Copied.</param>
        /// <param name="resolveEndpoint">Finds an endpoint by name (case ignored), or returns null. Required.</param>
        /// <exception cref="ArgumentNullException"><paramref name="resolveEndpoint"/> is null.</exception>
        public EndpointRouter(RoutingProfile? profile, Func<string, EndpointConfig?> resolveEndpoint)
        {
            _ResolveEndpoint = resolveEndpoint ?? throw new ArgumentNullException(nameof(resolveEndpoint));
            _Profile = profile?.Clone();
            if (_Profile != null)
            {
                foreach (RoutingRule rule in _Profile.Rules)
                {
                    if (rule?.When?.ContextAbovePercent != null) UsesContextPercent = true;
                }
            }
        }

        /// <summary>
        /// A router over a fixed list of endpoints.
        /// </summary>
        /// <param name="profile">The active profile, or null.</param>
        /// <param name="endpoints">The configured endpoints. Null means none.</param>
        /// <returns>The router.</returns>
        public static EndpointRouter ForEndpoints(RoutingProfile? profile, IEnumerable<EndpointConfig>? endpoints)
        {
            List<EndpointConfig> list = endpoints == null ? new List<EndpointConfig>() : new List<EndpointConfig>(endpoints);
            return new EndpointRouter(profile, name =>
            {
                foreach (EndpointConfig endpoint in list)
                {
                    if (endpoint != null && String.Equals(endpoint.Name, name, StringComparison.OrdinalIgnoreCase)) return endpoint;
                }

                return null;
            });
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Pick the endpoint for one call.
        /// </summary>
        /// <param name="context">The call. Required.</param>
        /// <param name="fallback">The run's own endpoint, used when no rule matches. Required.</param>
        /// <returns>The decision; never null.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public RoutingDecision Route(RoutingContext context, EndpointConfig fallback)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (fallback == null) throw new ArgumentNullException(nameof(fallback));
            if (_Profile == null) return new RoutingDecision(fallback, null, -1, null, false, null);

            for (int i = 0; i < _Profile.Rules.Count; i++)
            {
                RoutingRule rule = _Profile.Rules[i];
                if (rule == null || !Matches(rule.When, context)) continue;

                string label = rule.Label(i);
                if (String.Equals(rule.Endpoint, fallback.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return new RoutingDecision(fallback, _Profile.Name, i, label, false, null);
                }

                EndpointConfig? target = String.IsNullOrEmpty(rule.Endpoint) ? null : _ResolveEndpoint(rule.Endpoint);
                if (target == null)
                {
                    string warning = "Routing rule '" + label + "' names endpoint '" + rule.Endpoint + "', which is not configured; using '" + fallback.Name + "'.";
                    return new RoutingDecision(fallback, _Profile.Name, i, label, true, warning);
                }

                return new RoutingDecision(target, _Profile.Name, i, label, false, null);
            }

            return new RoutingDecision(fallback, _Profile.Name, -1, null, false, null);
        }

        /// <summary>
        /// Whether a rule's conditions hold for a call. Null or empty conditions always hold.
        /// </summary>
        /// <param name="when">The conditions.</param>
        /// <param name="context">The call. Required.</param>
        /// <returns>True when every set condition holds.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        public static bool Matches(RoutingCondition? when, RoutingContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (when == null || when.IsEmpty) return true;

            if (when.Mode != null && !String.Equals(when.Mode, context.PlanMode ? "plan" : "normal", StringComparison.Ordinal)) return false;
            if (when.CallKind != null && !String.Equals(when.CallKind, context.CallKind, StringComparison.Ordinal)) return false;
            if (when.Subagent != null && (String.IsNullOrEmpty(context.Subagent) || !ApprovalGlob.IsMatch(context.Subagent, when.Subagent, true))) return false;
            if (when.ContextAbovePercent.HasValue && (!context.ContextPercent.HasValue || context.ContextPercent.Value <= when.ContextAbovePercent.Value)) return false;
            if (when.SpendTodayAboveUsd.HasValue && context.SpendTodayUsd <= when.SpendTodayAboveUsd.Value) return false;
            return true;
        }

        #endregion
    }
}
