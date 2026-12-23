namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.Rendering;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// The <c>/routing</c> command of the interactive shell: lists the routing profiles from routing.json with their
    /// rules, the spend caps, and today's spend; <c>/routing &lt;name&gt;</c> makes a profile active and
    /// <c>/routing off</c> turns routing off. The choice is saved to routing.json (so every surface agrees) and applies
    /// from the next turn.
    /// </summary>
    internal sealed class TuiRoutingCommands
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly Func<RoutingStore> _StoreFactory;
        private readonly Func<MuxSettings> _Settings;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiRoutingCommands"/> class.
        /// </summary>
        /// <param name="shell">The shell. Must not be null.</param>
        /// <param name="storeFactory">Creates the routing store; null uses the active configuration directory.</param>
        /// <param name="settings">Supplies the settings (spend caps); null loads them.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal TuiRoutingCommands(ITuiShell shell, Func<RoutingStore>? storeFactory = null, Func<MuxSettings>? settings = null)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _StoreFactory = storeFactory ?? (() => new RoutingStore());
            _Settings = settings ?? SettingsLoader.LoadSettings;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Reads the active profile and today's spend in the background, then refreshes the sidebar. Never throws.
        /// </summary>
        /// <returns>A task that completes when the refresh is done.</returns>
        internal async Task RefreshAsync()
        {
            try
            {
                await TuiRoutingSession.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
                _Shell.RefreshSidebar();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException || ex is InvalidOperationException || ex is ArgumentException)
            {
                // The sidebar keeps its last values; /routing reports problems.
            }
        }

        /// <summary>
        /// Handles <c>/routing [list | &lt;profile&gt; | off]</c>.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void Handle(string argument)
        {
            string verb = (argument ?? string.Empty).Trim();
            try
            {
                RoutingStore store = _StoreFactory();
                if (verb.Length == 0 || String.Equals(verb, "list", StringComparison.OrdinalIgnoreCase))
                {
                    WriteList(store.Load());
                    return;
                }

                if (verb.Contains(' ', StringComparison.Ordinal))
                {
                    _Shell.WriteNotice(Loc.T("routing.cmd.usage"));
                    return;
                }

                RoutingConfig config = store.Load();
                bool off = String.Equals(verb, RoutingRuntime.Off, StringComparison.OrdinalIgnoreCase);
                if (!off && config.Find(verb) == null)
                {
                    _Shell.WriteNotice(Loc.T("routing.cmd.unknown", verb));
                    return;
                }

                RoutingConfig saved = store.SetActive(off ? null : verb);
                TuiRoutingSession.LaunchProfile = null;
                TuiRoutingSession.ForTurn(_Settings(), store.ConfigDirectory);
                _Shell.WriteNotice(saved.ActiveProfile == null ? Loc.T("routing.cmd.turnedOff") : Loc.T("routing.cmd.selected", saved.ActiveProfile));
                _Shell.RefreshSidebar();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is System.Text.Json.JsonException || ex is InvalidOperationException)
            {
                _Shell.WriteNotice(Loc.T("routing.cmd.error", ex.Message));
            }
        }

        #endregion

        #region Private-Methods

        private void WriteList(RoutingConfig config)
        {
            string active = TuiRoutingSession.LaunchProfile ?? config.ActiveProfile ?? Loc.T("routing.cmd.off");
            if (config.Profiles.Count == 0)
            {
                _Shell.WriteNotice(Loc.T("routing.cmd.none"));
            }
            else
            {
                _Shell.WriteNotice(Loc.T("routing.cmd.header", active));
                foreach (RoutingProfile profile in config.Profiles)
                {
                    if (profile == null) continue;
                    bool isActive = String.Equals(profile.Name, active, StringComparison.OrdinalIgnoreCase);
                    _Shell.WriteNotice(Loc.T("routing.cmd.profileLine", isActive ? "* " : "  ", profile.Name, profile.Rules.Count));
                    for (int i = 0; i < profile.Rules.Count; i++)
                    {
                        RoutingRule rule = profile.Rules[i];
                        if (rule == null) continue;
                        _Shell.WriteNotice(Loc.T("routing.cmd.ruleLine", i + 1, rule.Label(i), RoutingEventText.Conditions(rule.When), rule.Endpoint));
                    }
                }

                List<string> endpoints = new List<string>();
                try
                {
                    foreach (EndpointConfig endpoint in new Mux.Core.Endpoints.EndpointStore(_StoreFactory().ConfigDirectory).Load()) endpoints.Add(endpoint.Name);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
                {
                    endpoints = new List<string>();
                }

                foreach (string warning in RoutingValidator.Warnings(config, endpoints)) _Shell.WriteNotice(Loc.T("routing.cmd.warning", warning));
            }

            MuxSettings settings = _Settings();
            double? today = TuiRoutingSession.SpendTodayUsd;
            _Shell.WriteNotice(Loc.T("routing.cmd.limits", RoutingEventText.Cap(settings.Limits.MaxRunUsd), RoutingEventText.Cap(settings.Limits.MaxDailyUsd), today.HasValue ? Mux.Core.Agent.SpendCapGuard.Usd(today.Value) : Loc.T("routing.cmd.capOff")));
            _Shell.WriteNotice(Loc.T("routing.cmd.usage"));
        }

        #endregion
    }
}
