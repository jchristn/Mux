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
                if (code == RestartRequested) Console.WriteLine("mux server restarting.");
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
                Console.Error.WriteLine("mux serve: " + options.Error);
                return 2;
            }

            foreach (string warning in options.Warnings) Console.Error.WriteLine("mux serve: warning: " + warning);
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
                Console.Error.WriteLine("mux serve: " + e.Message);
                return 2;
            }

            string sessionsDir = Path.Combine(SettingsLoader.GetConfigDirectory(), "sessions");
            SessionStore sessionStore = new SessionStore(sessionsDir);

            // Usage telemetry: open the shared store (written by every mux instance) so the dashboard can
            // query it, and hand the server a recorder so its own chat calls are captured too. Best-effort —
            // a disabled/unopenable store yields empty dashboard data and a no-op recorder.
            Mux.Hosting.MuxObservabilityHost? observability = Mux.Hosting.MuxObservabilityHost.Current;
            using Mux.Core.Telemetry.UsageTelemetry usageTelemetry = Mux.Core.Telemetry.UsageTelemetry.Create(
                settings, SettingsLoader.GetConfigDirectory(), observability?.CreateLogSink("Mux.UsageTelemetry"));
            Mux.Core.Telemetry.UsageQueryService? usageQuery = usageTelemetry.CreateQueryService(
                () => SettingsLoader.LoadPricing(),
                new Mux.Core.Telemetry.SessionStoreMetadataIndex(sessionStore));

            using MuxServer server = new MuxServer(
                rest,
                Defaults.ProductVersion,
                sessionStore,
                () => SettingsLoader.LoadEndpoints(),
                logger: observability?.CreateLogSink("Mux.Server"),
                usageQuery: usageQuery,
                usageRecorder: usageTelemetry.Recorder,
                allowInteractiveTools: allowTools);

            try
            {
                server.Start();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("mux serve: failed to start server: " + ex.Message);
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
            // Two-space indent, each label padded to the widest one ("dashboard"/"websocket") so every colon
            // lines up in the same column with a space on either side of it.
            const int labelWidth = 9;
            string valueIndent = new string(' ', 2 + labelWidth + 3); // aligns continuation lines under the values
            Console.WriteLine("mux server listening on " + server.BaseUrl);
            Console.WriteLine("  " + "dashboard".PadRight(labelWidth) + " : " + server.BaseUrl + "/dashboard");
            Console.WriteLine("  " + "health".PadRight(labelWidth) + " : " + server.BaseUrl + "/v3.0/api/health");
            Console.WriteLine("  " + "websocket".PadRight(labelWidth) + " : " + server.BaseUrl.Replace("http", "ws") + "/v3.0/ws");
            Console.WriteLine("  " + "api key".PadRight(labelWidth) + " : " + (options.KeyGenerated ? apiKey + " (new; shown once)" : MaskKey(apiKey)));
            Console.WriteLine(valueIndent + "send as 'Authorization: Bearer <key>'; the full key is rest.apiKey in settings.json");
            Console.WriteLine(valueIndent + "run with --open to open the dashboard signed in");
            if (observability != null && observability.IsEnabled)
            {
                ObservabilitySettings otel = settings.Observability;
                Console.WriteLine("  " + "telemetry".PadRight(labelWidth) + " : exporting as '" + otel.ServiceName + "'"
                    + (otel.OtlpEnabled ? " via OTLP " + otel.OtlpEndpoint : string.Empty));
                if (observability.PrometheusScrapeUrl != null)
                {
                    Console.WriteLine(valueIndent + "metrics at " + observability.PrometheusScrapeUrl);
                }
            }
            Console.WriteLine("  " + "cloud".PadRight(labelWidth) + " : " + cloud.Status.Describe());
            bool cloudApprovals = settings.Cloud.IsEnrolled && settings.Cloud.Enabled && settings.Cloud.AllowRemoteToolApproval;
            string toolsLine;
            if (allowTools) toolsLine = "interactive (mutating tools prompt the browser for approval)";
            else if (cloudApprovals) toolsLine = "interactive while connected to Mux Cloud (mutating tools prompt for approval); read-only otherwise";
            else toolsLine = "read-only (mutating tools denied; enable with --allow-tools)";
            Console.WriteLine("  " + "tools".PadRight(labelWidth) + " : " + toolsLine);
            Console.WriteLine();
            Console.WriteLine("Press Ctrl+C to stop.");
            Console.WriteLine();
            if (options.Open && !Mux.Core.Utility.SystemBrowser.Open(DashboardLaunch.CreateUrl(server, null)))
            {
                Console.Error.WriteLine("mux serve: could not open a browser; open " + server.BaseUrl + "/dashboard and sign in with the API key.");
            }

            using ManualResetEventSlim stopped = new ManualResetEventSlim(false);
            ConsoleCancelEventHandler handler = (sender, e) =>
            {
                e.Cancel = true;
                stopped.Set();
            };
            Console.CancelKeyPress += handler;
            bool restart = false;
            server.Admin.RestartRequested += (sender, e) =>
            {
                restart = true;
                stopped.Set();
            };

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
            Console.WriteLine("mux server stopped.");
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
