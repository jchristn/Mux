namespace Mux.Core.Endpoints.Routing
{
    using System;
    using Mux.Core.Models;

    /// <summary>
    /// The router's answer for one call: the endpoint to use and the rule that chose it.
    /// <para>Thread safety: immutable after construction.</para>
    /// </summary>
    public sealed class RoutingDecision
    {
        #region Public-Members

        /// <summary>Label recorded when no rule matched and the run's own endpoint is used.</summary>
        public const string DefaultLabel = "default";

        /// <summary>The endpoint to call. Never null.</summary>
        public EndpointConfig Endpoint { get; }

        /// <summary>The profile name, or null when routing is off.</summary>
        public string? ProfileName { get; }

        /// <summary>The matching rule's 0-based position, or -1 when no rule matched.</summary>
        public int RuleIndex { get; }

        /// <summary>The matching rule's label (its name or <c>rule N</c>), or <see cref="DefaultLabel"/>.</summary>
        public string RuleLabel { get; }

        /// <summary>True when a rule matched but its endpoint is not configured, so the run's own endpoint is used.</summary>
        public bool FellBack { get; }

        /// <summary>Why the decision fell back, or null.</summary>
        public string? Warning { get; }

        /// <summary>True when a rule matched and its endpoint is in use.</summary>
        public bool Matched => RuleIndex >= 0 && !FellBack;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="endpoint">The endpoint to call. Required.</param>
        /// <param name="profileName">The profile name, or null.</param>
        /// <param name="ruleIndex">The rule's position, or -1.</param>
        /// <param name="ruleLabel">The rule's label; null or blank uses <see cref="DefaultLabel"/>.</param>
        /// <param name="fellBack">True when the matched rule's endpoint was missing.</param>
        /// <param name="warning">Why it fell back, or null.</param>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> is null.</exception>
        public RoutingDecision(EndpointConfig endpoint, string? profileName, int ruleIndex, string? ruleLabel, bool fellBack, string? warning)
        {
            Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
            ProfileName = profileName;
            RuleIndex = ruleIndex < 0 ? -1 : ruleIndex;
            RuleLabel = String.IsNullOrWhiteSpace(ruleLabel) ? DefaultLabel : ruleLabel!;
            FellBack = fellBack;
            Warning = warning;
        }

        #endregion
    }
}
