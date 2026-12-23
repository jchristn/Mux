namespace Mux.Core.Setup
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;

    /// <summary>
    /// The shared "is there an update?" answer every surface shows. It reads the last check from
    /// <c>update-check.json</c> without touching the network, runs a background check at most once a day when
    /// <see cref="UpdatePolicy"/> allows, and runs a check on request. It never installs anything.
    /// <para>Thread safety: safe to call concurrently; the record file is replaced in one rename.</para>
    /// </summary>
    public class UpdateNotifier
    {
        #region Private-Members

        private readonly string _RecordPath;
        private readonly Func<UpdateServiceOptions> _OptionsFactory;
        private readonly Func<DateTime> _Clock;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="configDirectory">The config folder holding <c>update-check.json</c>. Required.</param>
        /// <param name="optionsFactory">Builds the update service options (install, version, feed) for a check. Required.</param>
        /// <param name="clock">The current UTC time, or null for the system clock.</param>
        /// <exception cref="ArgumentNullException"><paramref name="configDirectory"/> or <paramref name="optionsFactory"/> is null.</exception>
        public UpdateNotifier(string configDirectory, Func<UpdateServiceOptions> optionsFactory, Func<DateTime>? clock = null)
        {
            ArgumentNullException.ThrowIfNull(configDirectory);
            _RecordPath = UpdateCheckRecord.PathIn(configDirectory);
            _OptionsFactory = optionsFactory ?? throw new ArgumentNullException(nameof(optionsFactory));
            _Clock = clock ?? (() => DateTime.UtcNow);
        }

        /// <summary>
        /// A notifier for this process: the detected install, the product version, and the active config folder.
        /// </summary>
        /// <returns>The notifier.</returns>
        public static UpdateNotifier ForCurrentProcess()
        {
            InstallInfo install = InstallDetector.DetectCurrent();
            return new UpdateNotifier(Mux.Core.Settings.SettingsLoader.GetConfigDirectory(), () => new UpdateServiceOptions { Install = install });
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The last known answer, read from the record without using the network.
        /// </summary>
        /// <returns>The result; <see cref="UpdateCheckResult.LatestVersion"/> is null when no check has succeeded.</returns>
        public UpdateCheckResult Cached()
        {
            UpdateServiceOptions options = _OptionsFactory();
            UpdateCheckRecord record = UpdateCheckRecord.Load(_RecordPath);
            return UpdateCheckResult.For(options.Install, options.CurrentVersion, record.LatestVersion, record.CheckedUtc, record.ReleaseUrl);
        }

        /// <summary>
        /// Run a background check when the policy allows and none was attempted in the last day. Failures are quiet:
        /// they are recorded as an attempt and never thrown.
        /// </summary>
        /// <param name="settings">The update settings; null counts as the defaults.</param>
        /// <param name="token">Cancellation.</param>
        /// <returns>The fresh result, or null when no check ran.</returns>
        public async Task<UpdateCheckResult?> RefreshIfDueAsync(UpdateSettings? settings, CancellationToken token)
        {
            UpdateServiceOptions options = _OptionsFactory();
            if (!UpdatePolicy.AllowsBackgroundCheck(settings, options.Install, options.GetEnvironment)) return null;
            if (!UpdateCheckRecord.Load(_RecordPath).IsDue(_Clock(), UpdatePolicy.CheckInterval)) return null;
            try
            {
                return await CheckNowAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>
        /// Check now, whatever the policy and the last check, and record the answer. Network problems are reported
        /// in <see cref="UpdateCheckResult.Error"/>, and the last good answer is kept.
        /// </summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>The result. Never null.</returns>
        /// <exception cref="OperationCanceledException">Canceled by <paramref name="token"/>.</exception>
        public async Task<UpdateCheckResult> CheckNowAsync(CancellationToken token)
        {
            UpdateCheckResult result;
            using (UpdateService service = new UpdateService(_OptionsFactory()))
            {
                result = await service.CheckAsync(token).ConfigureAwait(false);
            }

            UpdateCheckRecord record = UpdateCheckRecord.Load(_RecordPath);
            record.LastAttemptUtc = _Clock();
            if (result.Error == null)
            {
                record.CheckedUtc = result.CheckedUtc ?? _Clock();
                record.LatestVersion = result.LatestVersion;
                record.ReleaseUrl = result.ReleaseUrl;
            }

            record.TrySave(_RecordPath);
            return result;
        }

        #endregion
    }
}
