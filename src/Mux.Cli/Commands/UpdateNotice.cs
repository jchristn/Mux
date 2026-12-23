namespace Mux.Cli.Commands
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Setup;
    using Mux.Localization;

    /// <summary>
    /// The interactive terminal's start-up update hook: removes files an earlier Windows update moved aside, prints a
    /// one-line notice when the last check found a newer release (from <c>update-check.json</c>, no network), and
    /// starts the daily background check when <see cref="UpdatePolicy"/> allows. It never throws and never installs.
    /// </summary>
    public static class UpdateNotice
    {
        #region Public-Methods

        /// <summary>
        /// Run the hook for the running mux, writing any notice to standard output.
        /// </summary>
        public static void ShowAndRefresh()
        {
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                ShowAndRefresh(Console.Out, UpdateCommandContext.ForCurrentProcess(), settings.Update);
            }
            catch (Exception)
            {
                // An update notice must never stop mux from starting.
            }
        }

        /// <summary>
        /// Run the hook with a given context.
        /// </summary>
        /// <param name="output">Receives the notice line.</param>
        /// <param name="context">The install, feed, and config folder.</param>
        /// <param name="settings">The update settings; null counts as the defaults.</param>
        /// <returns>The background check, or null when none started. It never faults.</returns>
        public static Task<UpdateCheckResult?>? ShowAndRefresh(TextWriter output, UpdateCommandContext context, UpdateSettings? settings)
        {
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(context);
            try
            {
                InstallInfo install = context.Options().Install;
                if (install.IsWindows && install.CanSelfUpdate) WindowsFileSwap.CleanupLeftovers(install.InstallRoot);

                UpdateNotifier notifier = context.Notifier();
                string? line = Line(notifier.Cached());
                if (line != null) output.WriteLine(line);
                return Task.Run(() => RefreshQuietlyAsync(notifier, settings));
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The notice for a check result, or null when there is nothing to say.
        /// </summary>
        /// <param name="result">The result. Required.</param>
        /// <returns>The line, or null.</returns>
        public static string? Line(UpdateCheckResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            if (!result.UpdateAvailable || result.LatestVersion == null) return null;
            string how = result.CanSelfUpdate
                ? Loc.T("cli.update.noticeRun")
                : result.UpdateCommand != null ? Loc.T("cli.update.noticeCommand", result.UpdateCommand) : Loc.T("cli.update.noticeDownload", result.ReleaseUrl ?? ReleaseFeed.DefaultBaseUrl + "/latest");
            return Loc.T("cli.update.notice", result.LatestVersion, result.CurrentVersion, how);
        }

        #endregion

        #region Private-Methods

        private static async Task<UpdateCheckResult?> RefreshQuietlyAsync(UpdateNotifier notifier, UpdateSettings? settings)
        {
            try
            {
                return await notifier.RefreshIfDueAsync(settings, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return null;
            }
        }

        #endregion
    }
}
