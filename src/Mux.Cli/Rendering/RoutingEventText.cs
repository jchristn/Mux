namespace Mux.Cli.Rendering
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Localization;

    /// <summary>
    /// The localized lines the terminal surfaces (the TUI transcript, interactive text mode, and <c>mux print</c> text
    /// output) show for routing and spend events, and the compact form of a rule's conditions.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class RoutingEventText
    {
        #region Public-Methods

        /// <summary>
        /// The line for a route notice.
        /// </summary>
        /// <param name="route">The event. Required.</param>
        /// <returns>The localized line.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="route"/> is null.</exception>
        public static string Route(RouteSelectedEvent route)
        {
            ArgumentNullException.ThrowIfNull(route);
            string line = Loc.T("routing.event.route", route.Profile, route.Rule, route.EndpointName, route.Model);
            return String.IsNullOrEmpty(route.Warning) ? line : line + " " + Loc.T("routing.event.routeWarning", route.Warning);
        }

        /// <summary>
        /// The warning line for a spend status, or null when there is nothing to warn about (only unpriced models are
        /// shown; the running totals go to the sidebar and the stop to the error line).
        /// </summary>
        /// <param name="spend">The event. Required.</param>
        /// <returns>The localized line, or null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="spend"/> is null.</exception>
        public static string? Spend(SpendStatusEvent spend)
        {
            ArgumentNullException.ThrowIfNull(spend);
            return String.IsNullOrEmpty(spend.UnpricedModel) ? null : Loc.T("routing.event.unpriced", spend.UnpricedModel);
        }

        /// <summary>
        /// A compact, language-neutral form of a rule's conditions, for example <c>callKind=compaction, subagent=explore*</c>.
        /// </summary>
        /// <param name="when">The conditions; null or empty gives the localized catch-all label.</param>
        /// <returns>The text.</returns>
        public static string Conditions(RoutingCondition? when)
        {
            if (when == null || when.IsEmpty) return Loc.T("routing.cmd.catchAll");
            List<string> parts = new List<string>();
            if (when.Mode != null) parts.Add("mode=" + when.Mode);
            if (when.Subagent != null) parts.Add("subagent=" + when.Subagent);
            if (when.CallKind != null) parts.Add("callKind=" + when.CallKind);
            if (when.ContextAbovePercent.HasValue) parts.Add("context>" + when.ContextAbovePercent.Value.ToString(CultureInfo.InvariantCulture) + "%");
            if (when.SpendTodayAboveUsd.HasValue) parts.Add("spendToday>" + SpendCapGuard.Usd(when.SpendTodayAboveUsd.Value));
            return String.Join(", ", parts);
        }

        /// <summary>
        /// A cap for display: the amount, or the localized "none".
        /// </summary>
        /// <param name="usd">The cap, or null.</param>
        /// <returns>The text.</returns>
        public static string Cap(double? usd)
        {
            return usd.HasValue ? SpendCapGuard.Usd(usd.Value) : Loc.T("routing.cmd.capOff");
        }

        #endregion
    }
}
