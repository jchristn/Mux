namespace Mux.Agent
{
    using System;
    using System.Diagnostics;
    using Avalonia;
    using Avalonia.Controls;
    using Mux.Core.Settings;
    using Mux.Core.Startup;

    /// <summary>
    /// Entry point for the mux tray agent. Starts an Avalonia application whose only surface is the
    /// system-tray icon; there is no main window, so the process keeps running until the tray's Exit action
    /// shuts it down.
    /// </summary>
    public static class Program
    {
        /// <summary>
        /// Program entry point.
        /// </summary>
        /// <param name="args">Command-line arguments passed to the Avalonia lifetime.</param>
        /// <returns>The process exit code.</returns>
        public static int Main(string[] args)
        {
            string configDirectory = ResolveConfigDirectory();

            // Single-instance guard: only one tray agent may run at a time.
            AgentInstanceLock? instance = AgentInstanceLock.TryAcquire(configDirectory);
            if (instance == null)
            {
                Console.Error.WriteLine("Another mux agent is already running; exiting.");
                return 0;
            }

            // On first run, register the agent to start at login (idempotent, best-effort, opt-out via
            // MUX_AGENT_AUTOSTART=0), and move a mux 1.x registration to the current name. The .pkg, the
            // Windows installer, and the Linux packages also start the agent at login; registration here is a no-op
            // when one of them already did.
            TryRegisterStartup(configDirectory);

            Mux.Hosting.MuxObservabilityHost? observability = null;
            AgentHost host = new AgentHost();
            try
            {
                // One OpenTelemetry export host for the tray process (off unless observability is enabled in
                // settings); it collects the REST server's Watson and Mux signals and flushes on exit.
                observability = Mux.Hosting.MuxObservabilityHost.StartFromSettings(true, null);

                // The server and the Mux Cloud tunnel start before the tray icon, so they run even when the icon
                // cannot (for example at login while the screen is locked).
                try
                {
                    host.Start();
                }
                catch (Exception)
                {
                    // The tray stays up even if the server fails to bind; About/Exit still work.
                }

                App.SharedHost = host;
                try
                {
                    return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("mux agent: the tray icon could not start (" + ex.Message + "); the server keeps running and the agent restarts once a display is usable.");
                    WaitForDisplay();
                    return Relaunch(host, instance, ref observability);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("mux agent error: " + ex.Message);
                return 2;
            }
            finally
            {
                host.Stop();
                observability?.Dispose();
                instance.Dispose();
            }
        }

        // Runs without the icon until the platform says a display is usable (see AgentUiRecovery).
        private static void WaitForDisplay()
        {
            DateTime started = DateTime.UtcNow;
            while (true)
            {
                System.Threading.Thread.Sleep(TimeSpan.FromSeconds(AgentUiRecovery.CheckIntervalSeconds));
                double headless = (DateTime.UtcNow - started).TotalSeconds;
                if (AgentUiRecovery.ShouldRelaunch(DisplayProbe.IsUsable(), DisplayProbe.IsPrecise, headless)) return;
            }
        }

        // Stops the server and frees the single-instance lock, then lets the service manager start the agent again,
        // or starts a new copy when no manager will.
        private static int Relaunch(AgentHost host, AgentInstanceLock instance, ref Mux.Hosting.MuxObservabilityHost? observability)
        {
            host.Stop();
            observability?.Dispose();
            observability = null;
            instance.Dispose();
            if (AgentUiRecovery.IsSupervised(Environment.GetEnvironmentVariables()))
            {
                Console.Error.WriteLine("mux agent: a display is usable; exiting so the service manager restarts the agent with its tray icon.");
                return AgentUiRecovery.RelaunchExitCode;
            }

            try
            {
                string exePath = Environment.ProcessPath ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = false });
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("mux agent: could not restart itself: " + ex.Message);
            }

            return 0;
        }

        private static void TryRegisterStartup(string configDirectory)
        {
            try
            {
                string exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    StartupRegistrar.EnsureRegisteredOnFirstRun(exePath, configDirectory);
                }
            }
            catch (Exception)
            {
                // Never let startup registration prevent the agent from launching.
            }
        }

        private static string ResolveConfigDirectory()
        {
            try
            {
                return SettingsLoader.GetConfigDirectory();
            }
            catch (Exception)
            {
                return AppContext.BaseDirectory;
            }
        }

        /// <summary>
        /// Build the Avalonia application.
        /// </summary>
        /// <returns>The configured application builder.</returns>
        public static AppBuilder BuildAvaloniaApp()
        {
            // On macOS the agent is a menu-bar app: no Dock icon and no menu bar of its own until a window opens
            // (App switches the activation policy then), so it never shows up as "Avalonia Application".
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .With(new MacOSPlatformOptions { ShowInDock = false })
                .LogToTrace();
        }
    }
}
