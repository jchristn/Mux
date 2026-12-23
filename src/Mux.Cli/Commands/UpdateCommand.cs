namespace Mux.Cli.Commands
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Setup;
    using Mux.Localization;

    /// <summary>
    /// <c>mux update [--check] [--version &lt;v&gt;] [--json]</c>. A one-line install downloads the release, checks its
    /// minisign signature and SHA-256, and switches to it; any other install is told the command (or download) that
    /// updates it. <c>--check</c> only reports, and <c>--json</c> prints the check as JSON.
    /// </summary>
    public static class UpdateCommand
    {
        #region Public-Members

        /// <summary>Exit code when the check or the install failed. Nothing is changed.</summary>
        public const int FailedExitCode = 1;

        /// <summary>Exit code for a usage error.</summary>
        public const int UsageExitCode = 2;

        #endregion

        #region Private-Members

        private static readonly JsonSerializerOptions _Json = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Runs the command for the running mux.
        /// </summary>
        /// <param name="args">The arguments after <c>update</c>.</param>
        /// <param name="output">Receives normal output.</param>
        /// <param name="error">Receives errors.</param>
        /// <returns>0 on success, <see cref="FailedExitCode"/>, or <see cref="UsageExitCode"/>.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            return Run(args, output, error, UpdateCommandContext.ForCurrentProcess());
        }

        /// <summary>
        /// Runs the command with a given context.
        /// </summary>
        /// <param name="args">The arguments after <c>update</c>.</param>
        /// <param name="output">Receives normal output.</param>
        /// <param name="error">Receives errors.</param>
        /// <param name="context">The install, feed, and config folder to use.</param>
        /// <returns>0 on success, <see cref="FailedExitCode"/>, or <see cref="UsageExitCode"/>.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static int Run(string[] args, TextWriter output, TextWriter error, UpdateCommandContext context)
        {
            ArgumentNullException.ThrowIfNull(args);
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(error);
            ArgumentNullException.ThrowIfNull(context);

            bool checkOnly = false;
            bool json = false;
            string? version = null;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == "--check") checkOnly = true;
                else if (arg == "--json") json = true;
                else if (arg == "--version" && i + 1 < args.Length) version = args[++i];
                else if (arg.StartsWith("--version=", StringComparison.Ordinal)) version = arg.Substring("--version=".Length);
                else
                {
                    error.WriteLine(Loc.T("cli.update.unknownOption", arg));
                    error.WriteLine(Loc.T("cli.update.usage"));
                    return UsageExitCode;
                }
            }

            if (version != null && !ReleaseVersion.TryParse(version, out ReleaseVersion? _))
            {
                error.WriteLine(Loc.T("cli.update.badVersion", version));
                return UsageExitCode;
            }

            if (json && !checkOnly)
            {
                error.WriteLine(Loc.T("cli.update.jsonNeedsCheck"));
                return UsageExitCode;
            }

            return RunAsync(checkOnly, json, version, output, error, context, CancellationToken.None).GetAwaiter().GetResult();
        }

        #endregion

        #region Private-Methods

        private static async Task<int> RunAsync(bool checkOnly, bool json, string? version, TextWriter output, TextWriter error, UpdateCommandContext context, CancellationToken token)
        {
            UpdateServiceOptions options = context.Options();
            InstallInfo install = options.Install;
            if (checkOnly || !install.CanSelfUpdate || version == null)
            {
                UpdateCheckResult check = await context.Notifier().CheckNowAsync(token).ConfigureAwait(false);
                if (json)
                {
                    output.WriteLine(JsonSerializer.Serialize(check, _Json));
                    return check.Error == null ? 0 : FailedExitCode;
                }

                if (check.Error != null)
                {
                    error.WriteLine(Loc.T("cli.update.checkFailed", check.Error));
                    return FailedExitCode;
                }

                if (!check.UpdateAvailable && version == null)
                {
                    output.WriteLine(Loc.T("cli.update.upToDate", check.CurrentVersion));
                    return 0;
                }

                if (check.UpdateAvailable) output.WriteLine(Loc.T("cli.update.available", check.LatestVersion ?? string.Empty, check.CurrentVersion, check.ReleaseUrl ?? string.Empty));
                if (!install.CanSelfUpdate)
                {
                    output.WriteLine(HowToUpdate(install, check.ReleaseUrl));
                    return 0;
                }

                if (checkOnly)
                {
                    output.WriteLine(Loc.T("cli.update.runUpdate"));
                    return 0;
                }
            }

            return await InstallAsync(version, options, output, error, token).ConfigureAwait(false);
        }

        private static async Task<int> InstallAsync(string? version, UpdateServiceOptions options, TextWriter output, TextWriter error, CancellationToken token)
        {
            try
            {
                using (UpdateService service = new UpdateService(options))
                {
                    output.WriteLine(Loc.T("cli.update.installing", version ?? Loc.T("cli.update.latest"), service.BaseUrl));
                    UpdateInstallResult result = await service.InstallAsync(version, token).ConfigureAwait(false);
                    if (!result.Changed)
                    {
                        output.WriteLine(Loc.T("cli.update.upToDate", result.Version));
                        return 0;
                    }

                    output.WriteLine(Loc.T("cli.update.installed", result.Version, result.PreviousVersion));
                    output.WriteLine(Loc.T("cli.update.verified", result.SignedByKeyId, result.ArchiveSha256));
                    output.WriteLine(Loc.T("cli.update.newTerminal"));
                    return 0;
                }
            }
            catch (Exception ex) when (ex is UpdateFeedException || ex is UpdateVerificationException || ex is InvalidOperationException || ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                error.WriteLine(Loc.T("cli.update.failed", ex.Message));
                return FailedExitCode;
            }
        }

        private static string HowToUpdate(InstallInfo install, string? releaseUrl)
        {
            string? command = install.UpdateCommand;
            if (command != null) return Loc.T("cli.update.howTo", install.MethodName, command);
            return Loc.T("cli.update.howToDownload", install.MethodName, releaseUrl ?? Mux.Core.Setup.ReleaseFeed.DefaultBaseUrl + "/latest");
        }

        #endregion
    }
}
