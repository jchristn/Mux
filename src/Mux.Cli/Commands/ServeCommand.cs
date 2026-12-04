namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Sessions;
    using Mux.Localization;
    using Mux.Server;

    /// <summary>
    /// Implements <c>mux serve</c>: starts the opt-in local REST + WebSocket server over mux's in-process
    /// services and blocks until interrupted. The server binds to loopback and always requires its local API key
    /// (see <see cref="ServeOptions"/> for where the key comes from).
    /// </summary>
    public sealed class ServeCommand
    {
        private const int RestartRequested = -75;

        /// <summary>
        /// Run the server until Ctrl+C / SIGTERM. <c>POST /v3.0/api/restart</c> stops the server and starts it again in
        /// this process with the saved settings.
        /// </summary>
        /// <param name="args">Arguments after the <c>serve</c> verb.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Process exit code.</returns>
        public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
        {
            int code;
            do
            {
                code = await RunOnceAsync(args, cancellationToken).ConfigureAwait(false);
                if (code == RestartRequested) Console.WriteLine(Loc.T("cli.serve.restarting"));
            }
            while (code == RestartRequested && !cancellationToken.IsCancellationRequested);

            return code == RestartRequested ? 0 : code;
        }

        private async Task<int> RunOnceAsync(string[] args, CancellationToken cancellationToken)
        {
            MuxSettings settings = SettingsLoader.LoadSettings();
            RestServerSettings rest = settings.Rest;

            // Environment overrides, then CLI overrides (CLI wins). The key never needs the command line: see ServeOptions.
            ApplyEnvOverrides(rest);
            ServeOptions options = ServeOptions.Parse(args);
            if (options.Error != null)
            {
                Console.Error.WriteLine(Loc.T("cli.serve.error", options.Error));
                return 2;
            }

            foreach (string warning in options.Warnings) Console.Error.WriteLine(Loc.T("cli.serve.warning", warning));
            if (options.Host != null) rest.Hostname = options.Host;
            if (options.Port.HasValue) rest.Port = options.Port.Value;
            bool allowTools = options.AllowTools;
            string apiKey;
            try
            {
                apiKey = options.ResolveApiKey(settings, Environment.GetEnvironmentVariable("MUX_REST_APIKEY"));
            }
            catch (IOException e)
            {
                Console.Error.WriteLine(Loc.T("cli.serve.error", e.Message));
                return 2;
            }

            string sessionsDir = Path.Combine(SettingsLoader.GetConfigDirectory(), "sessions");
            SessionStore sessionStore = new SessionStore(sessionsDir);

            // Usage telemetry: open the shared store (written by every mux instance) so the dashboard can
            // query it, and hand the server a recorder so its own chat calls are captured too. Best-effort:
            // a disabled/unopenable store yields empty dashboard data and a no-op recorder.
            Mux.Hosting.MuxObservabilityHost? observability = Mux.Hosting.MuxObservabilityHost.Current;
            using Mux.Core.Telemetry.UsageTelemetry usageTelemetry = Mux.Core.Telemetry.UsageTelemetry.Create(
                settings, SettingsLoader.GetConfigDirectory(), observability?.CreateLogSink("Mux.UsageTelemetry")); // i18n: ignore
            Mux.Core.Telemetry.UsageQueryService? usageQuery = usageTelemetry.CreateQueryService(
                () => SettingsLoader.LoadPricing(),
                new Mux.Core.Telemetry.SessionStoreMetadataIndex(sessionStore));

            using MuxServer server = new MuxServer(
                rest,
                Defaults.ProductVersion,
                sessionStore,
                () => SettingsLoader.LoadEndpoints(),
                logger: observability?.CreateLogSink("Mux.Server"), // i18n: ignore
                usageQuery: usageQuery,
                usageRecorder: usageTelemetry.Recorder,
                allowInteractiveTools: allowTools);

            // Subscribe before the listener starts, so a restart requested as soon as the server answers is honored
            // instead of answering RestartUnavailable.
            using ManualResetEventSlim stopped = new ManualResetEventSlim(false);
            bool restart = false;
            server.Admin.RestartRequested += (sender, e) =>
            {
                restart = true;
                stopped.Set();
            };

            try
            {
                server.Start();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(Loc.T("cli.serve.startFailed", ex.Message));
                return 1;
            }

            // This process owns the hub port, so it runs the Mux Cloud tunnel when the machine is signed in.
            using Mux.Server.Cloud.CloudTunnelHost cloud = new Mux.Server.Cloud.CloudTunnelHost(server, Defaults.ProductVersion);
            cloud.Start();

            IReadOnlyList<string> wordmark = Console.IsOutputRedirected
                ? MuxBanner.WordmarkLines()
                : MuxBanner.ScrollbackLines(Mux.Core.Branding.BlockArt.TerminalMode());
            foreach (string line in wordmark) Console.WriteLine(line);
            Console.WriteLine();
            // Two-space indent, each label padded to the widest one so every colon lines up in the same column with
            // a space on either side of it.
            string[] labels = new string[]
            {
                Loc.T("cli.serve.labelDashboard"),
                Loc.T("cli.serve.labelHealth"),
                Loc.T("cli.serve.labelWebsocket"),
                Loc.T("cli.serve.labelApiKey"),
                Loc.T("cli.serve.labelTelemetry"),
                Loc.T("cli.serve.labelCloud"),
                Loc.T("cli.serve.labelTools")
            };
            int labelWidth = 0;
            foreach (string label in labels) labelWidth = Math.Max(labelWidth, label.Length);
            string valueIndent = new string(' ', 2 + labelWidth + 3); // aligns continuation lines under the values
            Console.WriteLine(Loc.T("cli.serve.listening", server.BaseUrl));
            Console.WriteLine("  " + labels[0].PadRight(labelWidth) + " : " + server.BaseUrl + "/dashboard");
            Console.WriteLine("  " + labels[1].PadRight(labelWidth) + " : " + server.BaseUrl + "/v3.0/api/health");
            Console.WriteLine("  " + labels[2].PadRight(labelWidth) + " : " + server.BaseUrl.Replace("http", "ws") + "/v3.0/ws");
            Console.WriteLine("  " + labels[3].PadRight(labelWidth) + " : " + (options.KeyGenerated ? Loc.T("cli.serve.apiKeyNew", apiKey) : MaskKey(apiKey)));
            Console.WriteLine(valueIndent + Loc.T("cli.serve.apiKeyHint"));
            Console.WriteLine(valueIndent + Loc.T("cli.serve.openHint"));
            if (observability != null && observability.IsEnabled)
            {
                ObservabilitySettings otel = settings.Observability;
                string telemetryLine = otel.OtlpEnabled
                    ? Loc.T("cli.serve.telemetryOtlp", otel.ServiceName, otel.OtlpEndpoint)
                    : Loc.T("cli.serve.telemetry", otel.ServiceName);
                Console.WriteLine("  " + labels[4].PadRight(labelWidth) + " : " + telemetryLine);
                if (observability.PrometheusScrapeUrl != null)
                {
                    Console.WriteLine(valueIndent + Loc.T("cli.serve.metrics", observability.PrometheusScrapeUrl));
                }
            }
            Console.WriteLine("  " + labels[5].PadRight(labelWidth) + " : " + cloud.Status.Describe());
            bool cloudApprovals = settings.Cloud.IsEnrolled && settings.Cloud.Enabled && settings.Cloud.AllowRemoteToolApproval;
            string toolsLine;
            if (allowTools) toolsLine = Loc.T("cli.serve.toolsInteractive");
            else if (cloudApprovals) toolsLine = Loc.T("cli.serve.toolsCloud");
            else toolsLine = Loc.T("cli.serve.toolsReadOnly");
            Console.WriteLine("  " + labels[6].PadRight(labelWidth) + " : " + toolsLine);
            Console.WriteLine();
            Console.WriteLine(Loc.T("cli.serve.pressCtrlC"));
            Console.WriteLine();
            if (options.Open && !Mux.Core.Utility.SystemBrowser.Open(DashboardLaunch.CreateUrl(server, null)))
            {
                Console.Error.WriteLine(Loc.T("cli.serve.browserFailed", server.BaseUrl));
            }

            ConsoleCancelEventHandler handler = (sender, e) =>
            {
                e.Cancel = true;
                stopped.Set();
            };
            Console.CancelKeyPress += handler;

            try
            {
                await Task.Run(() => stopped.Wait(cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected on cancellation.
            }
            finally
            {
                Console.CancelKeyPress -= handler;
                server.Stop();
            }

            if (restart) return RestartRequested;
            Console.WriteLine(Loc.T("cli.serve.stopped"));
            return 0;
        }

        private static void ApplyEnvOverrides(RestServerSettings rest)
        {
            string? host = Environment.GetEnvironmentVariable("MUX_REST_HOST");
            if (!string.IsNullOrWhiteSpace(host)) rest.Hostname = host;

            string? portValue = Environment.GetEnvironmentVariable("MUX_REST_PORT");
            if (!string.IsNullOrWhiteSpace(portValue) && int.TryParse(portValue, out int port)) rest.Port = port;

        }

        // Show the start and the last four characters only, so the key does not land in terminal scrollback or logs.
        private static string MaskKey(string key)
        {
            if (key.Length <= 12) return new string('*', key.Length);
            return key.Substring(0, 4) + new string('*', 8) + key.Substring(key.Length - 4);
        }
    }
}
