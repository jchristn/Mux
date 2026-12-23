namespace Mux.Core.Endpoints.Routing
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Everything a run needs for routing and spend caps: the router for the active profile, the caps, and where
    /// today's earlier spend comes from. Every surface builds one with <see cref="Load"/> and passes it on
    /// <c>AgentLoopOptions.Routing</c>, so routing and caps behave the same in the terminal, <c>mux print</c>, the
    /// server, the desktop app, and MCP runs.
    /// <para>Thread safety: immutable after construction.</para>
    /// </summary>
    public sealed class RoutingRuntime
    {
        #region Public-Members

        /// <summary>Value of <c>--routing</c> or <c>/routing</c> that turns routing off for the run.</summary>
        public const string Off = "off";

        /// <summary>The router; never null (routing off when no profile is active).</summary>
        public EndpointRouter Router { get; }

        /// <summary>The spend caps; never null (both off by default).</summary>
        public LimitsSettings Limits { get; }

        /// <summary>Reads today's earlier spend, or null when no cap or rule needs it.</summary>
        public IDailySpendSource? DailySpend { get; }

        /// <summary>
        /// The pricing table for spend caps and spend rules, used when the run has no pricing of its own. Null when
        /// neither a cap nor a spend rule is set.
        /// </summary>
        public PricingTable? Pricing { get; }

        /// <summary>The active profile's name, or null when routing is off.</summary>
        public string? ProfileName => Router.ProfileName;

        /// <summary>True when routing is on or a cap is set; otherwise a run behaves exactly as without routing.</summary>
        public bool Active => Router.Enabled || Limits.Enabled;

        /// <summary>Problems found while loading (a broken <c>routing.json</c>), shown to the user once. Never null.</summary>
        public IReadOnlyList<string> Notices { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="router">The router. Required.</param>
        /// <param name="limits">The caps; null means none.</param>
        /// <param name="dailySpend">Reads today's earlier spend; null counts it as 0.</param>
        /// <param name="notices">Load problems; null means none.</param>
        /// <param name="pricing">Prices calls when the run has no pricing of its own; null prices nothing.</param>
        /// <exception cref="ArgumentNullException"><paramref name="router"/> is null.</exception>
        public RoutingRuntime(EndpointRouter router, LimitsSettings? limits, IDailySpendSource? dailySpend, IReadOnlyList<string>? notices = null, PricingTable? pricing = null)
        {
            Pricing = pricing;
            Router = router ?? throw new ArgumentNullException(nameof(router));
            Limits = limits?.Clone() ?? new LimitsSettings();
            DailySpend = dailySpend;
            Notices = notices ?? Array.Empty<string>();
        }

        /// <summary>
        /// Load routing and caps for a run from the configuration directory: <c>routing.json</c>, <c>endpoints.json</c>,
        /// the <c>limits</c> settings, and (when a daily cap or a spend rule needs it) usage telemetry.
        /// </summary>
        /// <param name="settings">The settings; null means defaults (no caps).</param>
        /// <param name="profileOverride">A profile name from <c>--routing</c>, <c>off</c> to turn routing off, or null to
        /// use <c>activeProfile</c>.</param>
        /// <param name="configDirectory">The configuration directory; null uses the active one.</param>
        /// <returns>The runtime; never null. A broken <c>routing.json</c> loads as no routing, with a notice.</returns>
        /// <exception cref="ArgumentException"><paramref name="profileOverride"/> names no profile.</exception>
        public static RoutingRuntime Load(MuxSettings? settings, string? profileOverride = null, string? configDirectory = null)
        {
            string directory = String.IsNullOrWhiteSpace(configDirectory) ? SettingsLoader.GetConfigDirectory() : configDirectory!;
            List<string> notices = new List<string>();
            RoutingConfig config;
            try
            {
                config = new RoutingStore(directory).Load();
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                notices.Add("routing.json could not be read, so routing is off: " + ex.Message);
                config = new RoutingConfig();
            }

            RoutingProfile? profile = SelectProfile(config, profileOverride);
            List<EndpointConfig> endpoints = LoadEndpoints(directory, notices);
            LimitsSettings limits = settings?.Limits ?? new LimitsSettings();
            IDailySpendSource? daily = null;
            PricingTable? pricing = null;
            if (limits.Enabled || NeedsSpend(profile))
            {
                pricing = LoadPricing(notices);
                PricingTable table = pricing;
                daily = UsageDailySpendSource.FromSettings(settings, directory, () => table);
            }

            return new RoutingRuntime(new EndpointRouter(profile, name => Resolve(endpoints, name)), limits, daily, notices, pricing);
        }

        /// <summary>
        /// A runtime that does nothing (no routing, no caps).
        /// </summary>
        /// <returns>The runtime.</returns>
        public static RoutingRuntime None()
        {
            return new RoutingRuntime(new EndpointRouter(null, name => null), null, null);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Pick the endpoint for a side call (compaction, summary, or title) made outside the agent loop's main calls.
        /// </summary>
        /// <param name="callKind">The call kind.</param>
        /// <param name="fallback">The endpoint the call would otherwise use. Required.</param>
        /// <param name="planMode">True in plan mode.</param>
        /// <param name="subagent">The subagent name, or null.</param>
        /// <returns>The decision.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is null.</exception>
        public RoutingDecision RouteSideCall(string callKind, EndpointConfig fallback, bool planMode = false, string? subagent = null)
        {
            return Router.Route(new RoutingContext { CallKind = callKind, PlanMode = planMode, Subagent = subagent }, fallback);
        }

        /// <summary>
        /// Pick the endpoint for a side call using the active configuration on disk. Never throws: any problem keeps
        /// <paramref name="fallback"/>.
        /// </summary>
        /// <param name="settings">The settings, or null.</param>
        /// <param name="callKind">The call kind (for example <c>title</c>).</param>
        /// <param name="fallback">The endpoint the call would otherwise use. Required.</param>
        /// <returns>The endpoint to call.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is null.</exception>
        public static EndpointConfig ResolveSideCall(MuxSettings? settings, string callKind, EndpointConfig fallback)
        {
            if (fallback == null) throw new ArgumentNullException(nameof(fallback));
            try
            {
                return Load(settings).RouteSideCall(callKind, fallback).Endpoint;
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        #endregion

        #region Private-Methods

        private static RoutingProfile? SelectProfile(RoutingConfig config, string? profileOverride)
        {
            if (String.IsNullOrWhiteSpace(profileOverride)) return config.Find(config.ActiveProfile);
            if (String.Equals(profileOverride.Trim(), Off, StringComparison.OrdinalIgnoreCase)) return null;
            RoutingProfile? chosen = config.Find(profileOverride);
            if (chosen == null)
            {
                List<string> names = new List<string>();
                foreach (RoutingProfile p in config.Profiles) if (p != null) names.Add(p.Name);
                string known = names.Count == 0 ? "routing.json has no profiles" : "known profiles: " + String.Join(", ", names);
                throw new ArgumentException("No routing profile is named '" + profileOverride.Trim() + "' (" + known + ").", nameof(profileOverride));
            }

            return chosen;
        }

        private static bool NeedsSpend(RoutingProfile? profile)
        {
            if (profile == null) return false;
            foreach (RoutingRule rule in profile.Rules) if (rule?.When?.SpendTodayAboveUsd != null) return true;
            return false;
        }

        private static List<EndpointConfig> LoadEndpoints(string directory, List<string> notices)
        {
            try
            {
                return new EndpointStore(directory).Load();
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                notices.Add("endpoints.json could not be read for routing: " + ex.Message);
                return new List<EndpointConfig>();
            }
        }

        private static PricingTable LoadPricing(List<string> notices)
        {
            try
            {
                return SettingsLoader.LoadPricing();
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                notices.Add("pricing could not be loaded, so spend counts as $0: " + ex.Message);
                return new PricingTable();
            }
        }

        private static EndpointConfig? Resolve(List<EndpointConfig> endpoints, string name)
        {
            try
            {
                return EndpointResolver.Resolve(endpoints, name, null, null, null, null, null);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        #endregion
    }
}
