namespace Mux.Core.Endpoints.Routing
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Models;

    /// <summary>
    /// Checks a routing configuration: errors make it unsavable, warnings are shown but allowed (an endpoint that is
    /// not configured yet, a profile with no catch-all).
    /// </summary>
    public static class RoutingValidator
    {
        #region Public-Methods

        /// <summary>
        /// The errors that make a configuration unsavable.
        /// </summary>
        /// <param name="config">The configuration. Null is an error.</param>
        /// <returns>The errors; empty when valid.</returns>
        public static List<string> Validate(RoutingConfig? config)
        {
            List<string> errors = new List<string>();
            if (config == null)
            {
                errors.Add("the routing configuration is missing");
                return errors;
            }

            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int p = 0; p < config.Profiles.Count; p++)
            {
                RoutingProfile profile = config.Profiles[p];
                string where = "profile " + (p + 1);
                if (profile == null)
                {
                    errors.Add(where + ": is null");
                    continue;
                }

                if (profile.Name.Length == 0) errors.Add(where + ": 'name' is required");
                else if (!names.Add(profile.Name)) errors.Add(where + ": the name '" + profile.Name + "' is used twice");
                else where = "profile '" + profile.Name + "'";

                for (int r = 0; r < profile.Rules.Count; r++)
                {
                    RoutingRule rule = profile.Rules[r];
                    string at = where + ", rule " + (r + 1);
                    if (rule == null)
                    {
                        errors.Add(at + ": is null");
                        continue;
                    }

                    if (rule.Endpoint.Length == 0) errors.Add(at + ": 'endpoint' is required");
                    RoutingCondition? when = rule.When;
                    if (when == null) continue;
                    if (when.Mode != null && when.Mode != "plan" && when.Mode != "normal") errors.Add(at + ": 'mode' must be plan or normal");
                    if (when.CallKind != null && !RoutingCallKinds.IsKnown(when.CallKind)) errors.Add(at + ": 'callKind' must be one of " + String.Join(", ", RoutingCallKinds.All));
                    if (when.Subagent != null && !ApprovalGlob.IsValid(when.Subagent, out string reason)) errors.Add(at + ": 'subagent' " + reason);
                }
            }

            if (config.ActiveProfile != null && config.Find(config.ActiveProfile) == null)
            {
                errors.Add("activeProfile '" + config.ActiveProfile + "' is not one of the profiles");
            }

            return errors;
        }

        /// <summary>
        /// Warnings for a valid configuration: rules naming endpoints that are not configured, rules after a
        /// catch-all (never reached), and profiles with no catch-all.
        /// </summary>
        /// <param name="config">The configuration. Null gives none.</param>
        /// <param name="endpointNames">The configured endpoint names; null skips the endpoint check.</param>
        /// <returns>The warnings.</returns>
        public static List<string> Warnings(RoutingConfig? config, IEnumerable<string>? endpointNames)
        {
            List<string> warnings = new List<string>();
            if (config == null) return warnings;
            HashSet<string>? known = endpointNames == null ? null : new HashSet<string>(endpointNames, StringComparer.OrdinalIgnoreCase);
            foreach (RoutingProfile profile in config.Profiles)
            {
                if (profile == null) continue;
                bool catchAll = false;
                for (int r = 0; r < profile.Rules.Count; r++)
                {
                    RoutingRule rule = profile.Rules[r];
                    if (rule == null) continue;
                    string label = "profile '" + profile.Name + "', rule " + rule.Label(r);
                    if (catchAll) warnings.Add(label + " comes after a catch-all rule and is never reached");
                    if (known != null && rule.Endpoint.Length > 0 && !known.Contains(rule.Endpoint)) warnings.Add(label + " names endpoint '" + rule.Endpoint + "', which is not configured");
                    if (rule.IsCatchAll) catchAll = true;
                }

                if (!catchAll && profile.Rules.Count > 0) warnings.Add("profile '" + profile.Name + "' has no catch-all rule; unmatched calls use the run's own endpoint");
            }

            return warnings;
        }

        #endregion
    }
}
