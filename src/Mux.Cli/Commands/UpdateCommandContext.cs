namespace Mux.Cli.Commands
{
    using System;
    using Mux.Core.Settings;
    using Mux.Core.Setup;

    /// <summary>
    /// What <see cref="UpdateCommand"/> and <see cref="UpdateNotice"/> work with: how to build the update service
    /// options and where the shared check record lives. <see cref="ForCurrentProcess"/> describes the running mux;
    /// tests supply a feed on <c>127.0.0.1</c> and a fake install.
    /// <para>Thread safety: not thread-safe while being built; read-only use is safe.</para>
    /// </summary>
    public class UpdateCommandContext
    {
        #region Public-Members

        /// <summary>Builds the update service options. Never null.</summary>
        public Func<UpdateServiceOptions> Options { get; set; } = () => new UpdateServiceOptions();

        /// <summary>The config folder holding <c>update-check.json</c>. Never null.</summary>
        public string ConfigDirectory { get; set; } = string.Empty;

        #endregion

        #region Public-Methods

        /// <summary>
        /// The context for the running process: the detected install, the product version, and the active config folder.
        /// </summary>
        /// <returns>The context.</returns>
        public static UpdateCommandContext ForCurrentProcess()
        {
            InstallInfo install = InstallDetector.DetectCurrent();
            return new UpdateCommandContext
            {
                Options = () => new UpdateServiceOptions { Install = install },
                ConfigDirectory = SettingsLoader.GetConfigDirectory()
            };
        }

        /// <summary>
        /// The notifier that shares this context's check record.
        /// </summary>
        /// <returns>The notifier.</returns>
        public UpdateNotifier Notifier()
        {
            return new UpdateNotifier(ConfigDirectory, Options);
        }

        #endregion
    }
}
