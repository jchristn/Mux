namespace Mux.Server.Routes
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Setup;
    using Mux.Server.Http;

    /// <summary>
    /// <c>GET /v3.0/api/update</c>: whether a newer mux release is available, for the dashboard, desktop app, and tray.
    /// It reports and never installs; installing is <c>mux update</c> in a terminal. A plain call answers from the
    /// shared <c>update-check.json</c> (no network) and starts the daily background check when the
    /// <c>update.autoCheck</c> policy allows; <c>?refresh=true</c> checks the release feed now.
    /// <para>Thread safety: safe for concurrent requests.</para>
    /// </summary>
    public sealed class UpdateRoutes
    {
        #region Private-Members

        private readonly Func<UpdateNotifier> _Notifier;
        private readonly Func<UpdateSettings> _Settings;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Routes for the running mux: the detected install and the active config folder.
        /// </summary>
        public UpdateRoutes() : this(UpdateNotifier.ForCurrentProcess, CurrentSettings)
        {
        }

        /// <summary>
        /// Routes with a given notifier and settings source (tests use a feed on <c>127.0.0.1</c>).
        /// </summary>
        /// <param name="notifier">Builds the notifier. Required.</param>
        /// <param name="settings">Reads the update settings. Required.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public UpdateRoutes(Func<UpdateNotifier> notifier, Func<UpdateSettings> settings)
        {
            _Notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
            _Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Registers the route.
        /// </summary>
        /// <param name="routes">The route builder. Required.</param>
        /// <exception cref="ArgumentNullException"><paramref name="routes"/> is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Get("/v3.0/api/update", async (req) =>
            {
                string? refresh = req.Http.Request.Query.Elements["refresh"];
                bool now = string.Equals(refresh, "true", StringComparison.OrdinalIgnoreCase) || refresh == "1";
                req.Http.Response.StatusCode = 200;
                return await StatusAsync(now, CancellationToken.None).ConfigureAwait(false);
            }, Documentation.UpdateApiDoc.Get);
        }

        /// <summary>
        /// The update status the route returns.
        /// </summary>
        /// <param name="refresh">True to check the release feed now; false answers from the cached check.</param>
        /// <param name="token">Cancels a refresh.</param>
        /// <returns>The check result. Feed errors are in <see cref="UpdateCheckResult.Error"/>, never thrown.</returns>
        public async Task<object> StatusAsync(bool refresh, CancellationToken token)
        {
            UpdateNotifier notifier = _Notifier();
            if (refresh) return await notifier.CheckNowAsync(token).ConfigureAwait(false);

            UpdateSettings settings = _Settings();
            _ = Task.Run(() => notifier.RefreshIfDueAsync(settings, CancellationToken.None));
            return notifier.Cached();
        }

        #endregion

        #region Private-Methods

        private static UpdateSettings CurrentSettings()
        {
            try { return SettingsLoader.LoadSettings().Update; } catch (Exception) { return new UpdateSettings(); }
        }

        #endregion
    }
}
