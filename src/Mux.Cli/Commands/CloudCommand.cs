namespace Mux.Cli.Commands
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Startup;
    using Mux.Localization;

    /// <summary>
    /// <c>mux cloud login|logout|status|remote-approval</c>: connect this machine to Mux Cloud so the cloud dashboard
    /// and mobile app can use it from anywhere. <c>login</c> exchanges an email and password for a machine credential
    /// (the password is never stored) and starts the tray agent, which runs the tunnel.
    /// </summary>
    public static class CloudCommand
    {
        #region Public-Members

        /// <summary>Exit code for a usage error.</summary>
        public const int UsageExitCode = 2;

        /// <summary>Exit code when sign-in fails or the machine is not connected (status).</summary>
        public const int FailedExitCode = 1;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Runs the command.
        /// </summary>
        /// <param name="args">The arguments after <c>cloud</c>.</param>
        /// <param name="input">Reads the email and password when not given as options.</param>
        /// <param name="output">Receives normal output.</param>
        /// <param name="error">Receives errors.</param>
        /// <returns>0 on success; see the exit-code constants.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static int Run(string[] args, TextReader input, TextWriter output, TextWriter error)
        {
            ArgumentNullException.ThrowIfNull(args);
            ArgumentNullException.ThrowIfNull(input);
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(error);

            string verb = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : string.Empty;
            try
            {
                switch (verb)
                {
                    case "login":
                        return LoginAsync(args, input, output, error, CancellationToken.None).GetAwaiter().GetResult();
                    case "logout":
                        bool confirmed = CloudAccountService.LogoutAsync(CancellationToken.None).GetAwaiter().GetResult();
                        output.WriteLine(CloudAccountService.LogoutMessage(confirmed));
                        return 0;
                    case "status":
                        return Status(output);
                    case "remote-approval":
                        return RemoteApproval(args, output, error);
                    default:
                        PrintUsage(error);
                        return UsageExitCode;
                }
            }
            catch (ArgumentException e)
            {
                error.WriteLine(Loc.T("cli.cloud.error", e.Message));
                return UsageExitCode;
            }
            catch (CloudEnrollmentException e)
            {
                error.WriteLine(Loc.T("cli.cloud.error", e.Message));
                return FailedExitCode;
            }
        }

        /// <summary>
        /// Print a status in the shared multi-line format every surface uses.
        /// </summary>
        /// <param name="status">Status.</param>
        /// <param name="output">Destination.</param>
        /// <param name="signInCommand">The sign-in command for this surface. Default <c>mux cloud login</c>.</param>
        /// <param name="remoteOffCommand">The command that turns remote approval off. Default <c>mux cloud remote-approval off</c>.</param>
        public static void WriteStatus(CloudStatus status, TextWriter output, string signInCommand = "mux cloud login", string remoteOffCommand = "mux cloud remote-approval off") // i18n: ignore
        {
            ArgumentNullException.ThrowIfNull(status);
            ArgumentNullException.ThrowIfNull(output);
            bool enrolled = !string.IsNullOrEmpty(status.MachineId);
            output.WriteLine(Loc.T("cli.cloud.statusState", status.StateLabel));
            if (status.State != CloudStateEnum.Connected && !CloudStatusText.IsRedundant(status)) output.WriteLine("  " + status.Describe());
            output.WriteLine(Loc.T("cli.cloud.statusServer", status.ServerUrl));
            if (!string.IsNullOrEmpty(status.MachineName)) output.WriteLine(enrolled ? Loc.T("cli.cloud.statusMachineWithId", status.MachineName, status.MachineId) : Loc.T("cli.cloud.statusMachine", status.MachineName));
            if (!string.IsNullOrEmpty(status.AccountEmail)) output.WriteLine(Loc.T("cli.cloud.statusAccount", status.AccountEmail));
            if (enrolled)
            {
                output.WriteLine(status.AllowRemoteToolApproval ? Loc.T("cli.cloud.statusRemoteApprovalOn", remoteOffCommand) : Loc.T("cli.cloud.statusRemoteApprovalOff"));
            }

            if (status.LatencyMs.HasValue && status.State == CloudStateEnum.Connected) output.WriteLine(Loc.T("cli.cloud.statusLatency", status.LatencyMs.Value.ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
            if (status.RetryInSeconds.HasValue && status.State == CloudStateEnum.Reconnecting) output.WriteLine(Loc.T("cli.cloud.statusNextRetry", status.RetryInSeconds.Value.ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
            if (!enrolled || status.State == CloudStateEnum.SignedOut || status.State == CloudStateEnum.Revoked)
            {
                output.WriteLine(Loc.T("cli.cloud.statusSignIn", signInCommand));
                if (!enrolled) output.WriteLine("  " + CloudSignup.Hint(status.ServerUrl));
            }
        }

        #endregion

        #region Private-Methods

        private static void PrintUsage(TextWriter error)
        {
            error.WriteLine(Loc.T("cli.cloud.usage").Replace("\n", Environment.NewLine, StringComparison.Ordinal));
        }

        private static async Task<int> LoginAsync(string[] args, TextReader input, TextWriter output, TextWriter error, CancellationToken token)
        {
            string? email = null;
            string? server = null;
            string? name = null;
            bool passwordStdin = false;
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if ((a == "--email" || a == "-e") && i + 1 < args.Length) email = args[++i];
                else if (a == "--server" && i + 1 < args.Length) server = args[++i];
                else if (a == "--name" && i + 1 < args.Length) name = args[++i];
                else if (a == "--password-stdin") passwordStdin = true;
                else throw new ArgumentException(Loc.T("cli.cloud.unknownOption", a));
            }

            string effectiveServer = string.IsNullOrWhiteSpace(server) ? SettingsLoader.LoadSettings().Cloud.ServerUrl : server;
            output.WriteLine(CloudAccountService.RemoteAccessNotice);
            output.WriteLine(CloudSignup.Hint(effectiveServer));
            output.WriteLine();
            if (string.IsNullOrWhiteSpace(email))
            {
                output.Write(Loc.T("cli.cloud.emailPrompt"));
                email = input.ReadLine();
            }

            string? password;
            if (passwordStdin || Console.IsInputRedirected || !ReferenceEquals(input, Console.In))
            {
                if (!passwordStdin) output.Write(Loc.T("cli.cloud.passwordPrompt"));
                password = input.ReadLine();
            }
            else
            {
                output.Write(Loc.T("cli.cloud.passwordPromptWithHint", MaskedLineReader.RevealHint));
                output.Flush();
                password = MaskedLineReader.Read(() => Console.ReadKey(true), Console.Out);
                output.WriteLine();
            }

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password)) throw new ArgumentException(Loc.T("cli.cloud.credentialsRequired"));
            CloudSettings saved;
            try
            {
                saved = await CloudAccountService.LoginAsync(email, password, server, name, token).ConfigureAwait(false);
            }
            catch (CloudEnrollmentException e)
            {
                error.WriteLine(Loc.T("cli.cloud.error", e.Message));
                if (e.StatusCode == 401) error.WriteLine(CloudSignup.Hint(effectiveServer));
                return FailedExitCode;
            }

            output.WriteLine(Loc.T("cli.cloud.signedIn", saved.AccountEmail, saved.MachineName, saved.MachineId));

            AgentLauncher.EnsureRunning();
            CloudStatus status = await WaitForConnectionAsync(TimeSpan.FromSeconds(15), token).ConfigureAwait(false);
            WriteStatus(status, output);
            return 0;
        }

        private static int Status(TextWriter output)
        {
            CloudStatus status = CloudHubStatusClient.GetOrOfflineAsync(CancellationToken.None).GetAwaiter().GetResult();
            WriteStatus(status, output);
            return status.State == CloudStateEnum.Connected ? 0 : FailedExitCode;
        }

        private static int RemoteApproval(string[] args, TextWriter output, TextWriter error)
        {
            string value = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : string.Empty;
            if (value != "on" && value != "off")
            {
                error.WriteLine(Loc.T("cli.cloud.remoteApprovalUsage"));
                return UsageExitCode;
            }

            MuxSettings settings = SettingsLoader.LoadSettings();
            settings.Cloud.AllowRemoteToolApproval = value == "on";
            SettingsLoader.SaveSettings(settings);
            output.WriteLine(Loc.T(value == "on" ? "cli.cloud.remoteApprovalOn" : "cli.cloud.remoteApprovalOff"));
            return 0;
        }

        private static async Task<CloudStatus> WaitForConnectionAsync(TimeSpan timeout, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            int unanswered = 0;
            while (true)
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                CloudStatus? status = await CloudHubStatusClient.GetAsync(settings, token).ConfigureAwait(false);
                if (status == null)
                {
                    // No hub yet: the agent may still be starting. Give up after a few tries; the tunnel connects
                    // whenever the agent (or mux serve) runs.
                    if (++unanswered >= 4 || DateTime.UtcNow >= deadline)
                    {
                        return CloudAccountService.OfflineStatus(settings.Cloud, Loc.T("cli.cloud.agentNotRunning"), CloudReasonCodes.AgentNotRunning);
                    }
                }
                else if (status.State == CloudStateEnum.Connected || status.State == CloudStateEnum.SignedOut || status.State == CloudStateEnum.Revoked || DateTime.UtcNow >= deadline)
                {
                    return status;
                }

                await Task.Delay(500, token).ConfigureAwait(false);
            }
        }

        #endregion
    }
}
