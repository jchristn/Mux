namespace Mux.Cli.App
{
    using System;
    using System.IO;
    using System.Threading.Tasks;
    using Mux.Cli.Commands;
    using Mux.Core.Pricing;
    using Mux.Localization;

    /// <summary>
    /// The <c>/pricing</c> command of the interactive shell: where usage cost comes from, shown and changed the same way
    /// as <c>mux pricing</c>.
    /// </summary>
    internal sealed class TuiPricingCommands
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly Func<PricingService> _ServiceFactory;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiPricingCommands"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="serviceFactory">Creates the pricing service per command, or null for one over the active configuration directory.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal TuiPricingCommands(ITuiShell shell, Func<PricingService>? serviceFactory = null)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _ServiceFactory = serviceFactory ?? (() => new PricingService());
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// "/pricing [status | refresh | source [name] | show &lt;model&gt; | providers]". Refresh and switching run in the
        /// background; their outcome arrives as notices.
        /// </summary>
        /// <param name="argument">The text after <c>/pricing</c>; null or blank means status.</param>
        /// <returns>A task that completes when the command's output is written (immediately for local verbs).</returns>
        internal Task HandlePricingArgument(string argument)
        {
            string[] parts = (argument ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "status";
            PricingService service = _ServiceFactory();
            switch (verb)
            {
                case "status":
                    Write(output => PricingStatusWriter.WriteStatus(service.GetStatus(), output));
                    return Task.CompletedTask;
                case "refresh":
                    return RefreshAsync(service);
                case "source":
                    if (parts.Length < 2) goto case "status";
                    return SwitchAsync(service, parts[1]);
                case "show":
                    if (parts.Length < 2) break;
                    Write(output => PricingStatusWriter.WriteModel(service.Describe(parts[1]), output, detail: true));
                    return Task.CompletedTask;
                case "providers":
                    foreach (PricingProviderSummary provider in service.ListProviders())
                    {
                        _Shell.WriteNotice(Loc.T(provider.Active ? "cli.pricing.providerActive" : "cli.pricing.providerLine", provider.Name, provider.Description));
                    }

                    return Task.CompletedTask;
            }

            _Shell.WriteNotice(Loc.T("tui.pricing.usage"));
            return Task.CompletedTask;
        }

        /// <summary>
        /// Run <see cref="HandlePricingArgument"/> without waiting, for the command catalog.
        /// </summary>
        /// <param name="argument">The text after <c>/pricing</c>.</param>
        internal void Run(string argument)
        {
            _ = HandlePricingArgument(argument);
        }

        #endregion

        #region Private-Methods

        private async Task RefreshAsync(PricingService service)
        {
            _Shell.WriteNotice(Loc.T("tui.pricing.refreshing"));
            try
            {
                PricingRefreshResult result = await service.RefreshAsync(_Shell.ShutdownToken).ConfigureAwait(false);
                Write(output => PricingStatusWriter.WriteRefresh(result, output));
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task SwitchAsync(PricingService service, string source)
        {
            if (service.Registry.Find(source) == null)
            {
                _Shell.WriteNotice(Loc.T("cli.pricing.unknownSource", source, String.Join(", ", service.Registry.Names)));
                return;
            }

            try
            {
                PricingRefreshResult? result = await service.SetSourceAsync(source, true, _Shell.ShutdownToken).ConfigureAwait(false);
                _Shell.WriteNotice(Loc.T("cli.pricing.switched", source.Trim().ToLowerInvariant()));
                if (result != null) Write(output => PricingStatusWriter.WriteRefresh(result, output));
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException ex)
            {
                _Shell.WriteNotice(ex.Message);
            }
        }

        private void Write(Action<TextWriter> write)
        {
            using StringWriter buffer = new StringWriter();
            write(buffer);
            foreach (string line in buffer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                _Shell.WriteNotice(line.TrimEnd('\r'));
            }
        }

        #endregion
    }
}
