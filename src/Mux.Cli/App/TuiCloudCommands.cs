namespace Mux.Cli.App
{
    using System;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// The <c>/cloud</c> command of the interactive shell.
    /// </summary>
    internal sealed class TuiCloudCommands
    {
        #region Private-Members

        private readonly ITuiShell _Shell;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiCloudCommands"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiCloudCommands(ITuiShell shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// "/cloud [status | login | logout | remote-approval on|off]": connect this machine to Mux Cloud so the cloud
        /// dashboard and mobile app can use it from anywhere. The tray agent runs the tunnel; this shows and changes it.
        /// </summary>
        internal void HandleCloudArgument(string argument)
        {
            string[] parts = (argument ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "status";
            switch (verb)
            {
                case "status":
                    _ = ShowCloudStatusAsync();
                    return;
                case "login":
                    MuxSettings current = SettingsLoader.LoadSettings();
                    CloudLoginModal modal = new CloudLoginModal(current.Cloud.ServerUrl, current.Cloud.MachineName ?? Mux.Core.Cloud.CloudMachineInfo.Hostname(), current.Cloud.AccountEmail ?? (parts.Length > 1 ? parts[1] : string.Empty));
                    _Shell.App.Modals.Push(modal);
                    _ = ResolveCloudLoginAsync(modal);
                    return;
                case "logout":
                    _ = CloudLogoutAsync();
                    return;
                case "remote-approval":
                    string value = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;
                    if (value != "on" && value != "off")
                    {
                        _Shell.WriteNotice(Loc.T("tui.cloud.remoteApprovalUsage"));
                        return;
                    }

                    MuxSettings settings = SettingsLoader.LoadSettings();
                    settings.Cloud.AllowRemoteToolApproval = value == "on";
                    SettingsLoader.SaveSettings(settings);
                    _Shell.WriteNotice(value == "on"
                        ? Loc.T("tui.cloud.remoteApprovalOn")
                        : Loc.T("tui.cloud.remoteApprovalOff"));
                    return;
                default:
                    _Shell.WriteNotice(Loc.T("tui.cloud.usage"));
                    return;
            }
        }

        #endregion

        #region Private-Methods

        private async Task ShowCloudStatusAsync()
        {
            Mux.Core.Cloud.CloudStatus status = await Mux.Core.Cloud.CloudHubStatusClient.GetOrOfflineAsync(_Shell.ShutdownToken).ConfigureAwait(false);
            using System.IO.StringWriter text = new System.IO.StringWriter();
            Mux.Cli.Commands.CloudCommand.WriteStatus(status, text, "/cloud login", "/cloud remote-approval off");
            foreach (string line in text.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                _Shell.WriteNotice(line.TrimEnd('\r'));
            }

        }

        private async Task CloudLogoutAsync()
        {
            _Shell.WriteNotice(Loc.T("tui.cloud.signingOut"));
            try
            {
                bool confirmed = await Mux.Core.Cloud.CloudAccountService.LogoutAsync(_Shell.ShutdownToken).ConfigureAwait(false);
                _Shell.WriteNotice((confirmed ? "✓ " : "⚠ ") + Mux.Core.Cloud.CloudAccountService.LogoutMessage(confirmed));
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task ResolveCloudLoginAsync(CloudLoginModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is not CloudLoginInput input)
            {
                return;
            }

            _Shell.WriteNotice(Loc.T("tui.cloud.signingIn"));
            try
            {
                CloudSettings saved = await Mux.Core.Cloud.CloudAccountService.LoginAsync(input.Email, input.Password, string.IsNullOrWhiteSpace(input.ServerUrl) ? null : input.ServerUrl, string.IsNullOrWhiteSpace(input.MachineName) ? null : input.MachineName, _Shell.ShutdownToken).ConfigureAwait(false);
                _Shell.WriteNotice(Loc.T("tui.cloud.signedIn", saved.AccountEmail, saved.MachineName));
                Mux.Core.Startup.AgentLauncher.EnsureRunning();
                await Task.Delay(1500, _Shell.ShutdownToken).ConfigureAwait(false);
                await ShowCloudStatusAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is Mux.Core.Cloud.CloudEnrollmentException || ex is ArgumentException)
            {
                string server = string.IsNullOrWhiteSpace(input.ServerUrl) ? SettingsLoader.LoadSettings().Cloud.ServerUrl : input.ServerUrl;
                _Shell.WriteNotice("⚠ " + Mux.Core.Cloud.CloudSignup.ErrorMessage(ex, server));
            }
            catch (OperationCanceledException)
            {
            }
        }

        #endregion
    }
}
