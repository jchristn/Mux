namespace Mux.Desktop.Routing
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// The state behind the desktop Routing window: the profiles in <c>routing.json</c> (shared with the terminal
    /// <c>/routing</c> view, the web dashboard, and the REST API), the profile being edited, and the edits the window
    /// offers. Every edit works on a copy, is validated with <see cref="RoutingValidator"/>, and is saved at once; a
    /// rejected edit leaves the stored configuration unchanged.
    /// <para>Thread safety: not thread-safe; use from the UI thread.</para>
    /// </summary>
    public sealed class RoutingEditorModel
    {
        #region Public-Members

        /// <summary>The configuration as last loaded or saved. Never null.</summary>
        public RoutingConfig Config { get; private set; } = new RoutingConfig();

        /// <summary>The name of the profile being edited, or null when there are no profiles.</summary>
        public string? Selected { get; private set; }

        /// <summary>The profile being edited, or null.</summary>
        public RoutingProfile? SelectedProfile => Config.Find(Selected);

        #endregion

        #region Private-Members

        private readonly RoutingStore _Store;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate the model over a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The directory holding <c>routing.json</c>; null uses the default (<c>~/.mux</c> or <c>MUX_CONFIG_DIR</c>).</param>
        public RoutingEditorModel(string? configDirectory = null)
        {
            _Store = new RoutingStore(configDirectory);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Reload <c>routing.json</c>, keeping the selected profile when it still exists (otherwise the active one, or the first).
        /// </summary>
        /// <exception cref="IOException">The file could not be read.</exception>
        /// <exception cref="System.Text.Json.JsonException">The file is not valid JSON.</exception>
        public void Reload()
        {
            Config = _Store.Load();
            Reselect(Selected);
        }

        /// <summary>
        /// Select the profile to edit.
        /// </summary>
        /// <param name="name">The profile name; an unknown or null name selects the active profile, or the first.</param>
        public void Select(string? name)
        {
            Reselect(name);
        }

        /// <summary>
        /// Make a profile active, or turn routing off.
        /// </summary>
        /// <param name="name">The profile name, or null to turn routing off.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The validation errors; empty when saved.</returns>
        public Task<List<string>> SetActiveAsync(string? name, CancellationToken token)
        {
            RoutingConfig next = Config.Clone();
            next.ActiveProfile = String.IsNullOrWhiteSpace(name) ? null : name;
            return SaveAsync(next, Selected, token);
        }

        /// <summary>
        /// Add a profile, or rename and describe an existing one, keeping its rules and its active state.
        /// </summary>
        /// <param name="existing">The name of the profile to change, or null to add one.</param>
        /// <param name="name">The new name. Required.</param>
        /// <param name="description">The description; empty clears it.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The validation errors; empty when saved.</returns>
        public Task<List<string>> PutProfileAsync(string? existing, string name, string? description, CancellationToken token)
        {
            string trimmed = (name ?? String.Empty).Trim();
            RoutingConfig next = Config.Clone();
            RoutingProfile? profile = existing == null ? null : next.Find(existing);
            if (profile == null)
            {
                profile = new RoutingProfile();
                next.Profiles.Add(profile);
            }
            else if (next.ActiveProfile != null && String.Equals(next.ActiveProfile, profile.Name, StringComparison.OrdinalIgnoreCase))
            {
                next.ActiveProfile = trimmed;
            }

            profile.Name = trimmed;
            profile.Description = String.IsNullOrWhiteSpace(description) ? null : description.Trim();
            return SaveAsync(next, trimmed, token);
        }

        /// <summary>
        /// Remove the selected profile; when it was active, routing turns off.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The validation errors; empty when saved.</returns>
        public Task<List<string>> RemoveSelectedProfileAsync(CancellationToken token)
        {
            RoutingConfig next = Config.Clone();
            RoutingProfile? profile = next.Find(Selected);
            if (profile == null) return Task.FromResult(new List<string>());
            next.Profiles.Remove(profile);
            if (next.ActiveProfile != null && String.Equals(next.ActiveProfile, profile.Name, StringComparison.OrdinalIgnoreCase)) next.ActiveProfile = null;
            return SaveAsync(next, null, token);
        }

        /// <summary>
        /// Replace a rule of the selected profile, or append one.
        /// </summary>
        /// <param name="index">The zero-based index to replace, or null to append.</param>
        /// <param name="rule">The rule. Required.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The validation errors; empty when saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
        public Task<List<string>> PutRuleAsync(int? index, RoutingRule rule, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(rule);
            return EditRules(rules =>
            {
                if (index.HasValue && index.Value >= 0 && index.Value < rules.Count) rules[index.Value] = rule;
                else rules.Add(rule);
                return true;
            }, token);
        }

        /// <summary>
        /// Move a rule of the selected profile by one place.
        /// </summary>
        /// <param name="index">The zero-based index.</param>
        /// <param name="delta">-1 to move up, 1 to move down.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The validation errors; empty when saved or when the move is out of range (nothing changes).</returns>
        public Task<List<string>> MoveRuleAsync(int index, int delta, CancellationToken token)
        {
            return EditRules(rules =>
            {
                int target = index + delta;
                if (index < 0 || index >= rules.Count || target < 0 || target >= rules.Count) return false;
                RoutingRule moved = rules[index];
                rules.RemoveAt(index);
                rules.Insert(target, moved);
                return true;
            }, token);
        }

        /// <summary>
        /// Remove a rule of the selected profile.
        /// </summary>
        /// <param name="index">The zero-based index.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The validation errors; empty when saved or when the index is out of range.</returns>
        public Task<List<string>> RemoveRuleAsync(int index, CancellationToken token)
        {
            return EditRules(rules =>
            {
                if (index < 0 || index >= rules.Count) return false;
                rules.RemoveAt(index);
                return true;
            }, token);
        }

        /// <summary>
        /// Warnings for the stored configuration: rules after a catch-all, unconfigured endpoints, profiles without a catch-all.
        /// </summary>
        /// <param name="endpointNames">The configured endpoint names.</param>
        /// <returns>The warnings.</returns>
        public List<string> Warnings(IEnumerable<string>? endpointNames)
        {
            return RoutingValidator.Warnings(Config, endpointNames);
        }

        /// <summary>
        /// A compact, language-neutral form of a rule's conditions (the form the terminal shows), or the localized
        /// catch-all label.
        /// </summary>
        /// <param name="when">The conditions, or null.</param>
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
        /// The transcript notice for a route event.
        /// </summary>
        /// <param name="route">The event. Required.</param>
        /// <returns>The localized line.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="route"/> is null.</exception>
        public static string RouteNotice(RouteSelectedEvent route)
        {
            ArgumentNullException.ThrowIfNull(route);
            string line = Loc.T("routing.event.route", route.Profile, route.Rule, route.EndpointName, route.Model);
            return String.IsNullOrEmpty(route.Warning) ? line : line + " " + Loc.T("routing.event.routeWarning", route.Warning);
        }

        /// <summary>
        /// The transcript notice for a spend event: a warning for an unpriced model, otherwise null.
        /// </summary>
        /// <param name="spend">The event. Required.</param>
        /// <returns>The localized line, or null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="spend"/> is null.</exception>
        public static string? SpendNotice(SpendStatusEvent spend)
        {
            ArgumentNullException.ThrowIfNull(spend);
            return String.IsNullOrEmpty(spend.UnpricedModel) ? null : Loc.T("routing.event.unpriced", spend.UnpricedModel);
        }

        #endregion

        #region Private-Methods

        private void Reselect(string? preferred)
        {
            RoutingProfile? profile = Config.Find(preferred) ?? Config.Find(Config.ActiveProfile);
            if (profile == null && Config.Profiles.Count > 0) profile = Config.Profiles[0];
            Selected = profile?.Name;
        }

        private Task<List<string>> EditRules(Func<List<RoutingRule>, bool> edit, CancellationToken token)
        {
            RoutingConfig next = Config.Clone();
            RoutingProfile? profile = next.Find(Selected);
            if (profile == null || !edit(profile.Rules)) return Task.FromResult(new List<string>());
            return SaveAsync(next, Selected, token);
        }

        private async Task<List<string>> SaveAsync(RoutingConfig next, string? select, CancellationToken token)
        {
            List<string> errors = RoutingValidator.Validate(next);
            if (errors.Count > 0) return errors;
            await _Store.SaveAsync(next, token).ConfigureAwait(false);
            Config = next;
            Reselect(select);
            return errors;
        }

        #endregion
    }
}
