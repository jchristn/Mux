namespace Mux.Cli.App
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;

    /// <summary>
    /// The interactive shell's routing state: the profile chosen at launch (<c>--routing</c>), the profile chosen with
    /// <c>/routing</c>, and what the sidebar shows (the active profile and today's spend). Each turn reloads routing
    /// from disk through <see cref="ForTurn"/>, so an edit made in the dashboard or the desktop app applies to the next
    /// turn here, as it does everywhere.
    /// <para>Thread safety: the members are safe to read and write from any thread (one shell per process).</para>
    /// </summary>
    internal static class TuiRoutingSession
    {
        #region Private-Members

        private static readonly object _Lock = new object();
        private static string? _LaunchProfile = null;
        private static string? _ActiveProfile = null;
        private static double? _SpendTodayUsd = null;
        private static bool _Visible = false;

        #endregion

        #region Internal-Members

        /// <summary>The <c>--routing</c> value the shell was started with, or null. Cleared by <c>/routing</c>.</summary>
        internal static string? LaunchProfile
        {
            get { lock (_Lock) return _LaunchProfile; }
            set { lock (_Lock) _LaunchProfile = String.IsNullOrWhiteSpace(value) ? null : value.Trim(); }
        }

        /// <summary>The profile the last turn used, or null when routing is off.</summary>
        internal static string? ActiveProfile
        {
            get { lock (_Lock) return _ActiveProfile; }
        }

        /// <summary>Today's spend from the last spend status or refresh, or null when not known.</summary>
        internal static double? SpendTodayUsd
        {
            get { lock (_Lock) return _SpendTodayUsd; }
            set { lock (_Lock) _SpendTodayUsd = value; }
        }

        /// <summary>True when routing or a cap is on, so the sidebar shows the routing rows.</summary>
        internal static bool Visible
        {
            get { lock (_Lock) return _Visible; }
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Loads routing and caps for the next turn: the launch profile while it stands, otherwise routing.json's
        /// active profile. A launch profile that no longer exists falls back to the active one.
        /// </summary>
        /// <param name="settings">The settings; null loads them.</param>
        /// <param name="configDirectory">The configuration directory; null uses the active one.</param>
        /// <returns>The runtime; never null.</returns>
        internal static RoutingRuntime ForTurn(MuxSettings? settings = null, string? configDirectory = null)
        {
            MuxSettings effective = settings ?? LoadSettingsOrDefault();
            RoutingRuntime runtime;
            try
            {
                runtime = RoutingRuntime.Load(effective, LaunchProfile, configDirectory);
            }
            catch (ArgumentException)
            {
                LaunchProfile = null;
                runtime = RoutingRuntime.Load(effective, null, configDirectory);
            }

            lock (_Lock)
            {
                _ActiveProfile = runtime.ProfileName;
                _Visible = runtime.Active;
            }

            return runtime;
        }

        /// <summary>
        /// Refreshes the sidebar state (active profile and today's spend) from disk and usage telemetry.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the state is refreshed.</returns>
        internal static async Task RefreshAsync(CancellationToken token)
        {
            MuxSettings settings = LoadSettingsOrDefault();
            RoutingRuntime runtime = ForTurn(settings);
            if (!runtime.Active) return;
            IDailySpendSource source = runtime.DailySpend ?? UsageDailySpendSource.FromSettings(settings, SettingsLoader.GetConfigDirectory(), () => runtime.Pricing ?? SettingsLoader.LoadPricing());
            SpendTodayUsd = await source.GetSpendTodayUsdAsync(token).ConfigureAwait(false);
        }

        /// <summary>
        /// Forgets all state (tests and a new shell).
        /// </summary>
        internal static void Reset()
        {
            lock (_Lock)
            {
                _LaunchProfile = null;
                _ActiveProfile = null;
                _SpendTodayUsd = null;
                _Visible = false;
            }
        }

        #endregion

        #region Private-Methods

        private static MuxSettings LoadSettingsOrDefault()
        {
            try
            {
                return SettingsLoader.LoadSettings();
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException || ex is InvalidOperationException)
            {
                return new MuxSettings();
            }
        }

        #endregion
    }
}
