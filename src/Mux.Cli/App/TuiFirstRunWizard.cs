namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// The first-run setup wizard of the interactive shell.
    /// </summary>
    internal sealed class TuiFirstRunWizard
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiFirstRunWizard"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiFirstRunWizard(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Opens the first-run setup wizard on demand (the <c>/setup</c> command). Guides the user through
        /// defining an endpoint, checking connectivity, and sending a first prompt. Safe to call at any time.
        /// </summary>
        internal void OpenSetupWizard()
        {
            _ = RunFirstRunWizardAsync();
        }

        /// <summary>
        /// Schedules the first-run wizard. When the startup splash is showing, it waits for the user to dismiss
        /// the splash and only then launches the wizard, so the wizard replaces the splash rather than stacking
        /// over it. With no splash it launches on the next frame.
        /// </summary>
        internal void StartFirstRunWizardWhenReady()
        {
            if (!_Context.EnableFirstRunWizard)
            {
                return;
            }

            if (_Context.SplashModal != null)
            {
                _ = WaitForSplashThenStartWizardAsync();
            }
            else
            {
                _Shell.App.Post(MaybeStartFirstRunWizard);
            }
        }

        #endregion

        #region Private-Methods

        private async Task WaitForSplashThenStartWizardAsync()
        {
            try
            {
                await _Context.SplashModal!.Completion.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // If the splash faults or is cancelled, still offer the wizard.
            }

            // Marshal back onto the loop thread to push the wizard's first modal on the next frame.
            _Shell.App.Post(MaybeStartFirstRunWizard);
        }

        // Shows the first-run wizard automatically when there is no usable endpoint and setup has not been
        // completed. Best-effort and non-fatal: any failure to read state simply skips the auto-prompt.
        private void MaybeStartFirstRunWizard()
        {
            // Off unless the real launcher opted in, so test harnesses that drive the run loop are never
            // interrupted by an onboarding modal.
            if (!_Context.EnableFirstRunWizard)
            {
                return;
            }

            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                if (Mux.Core.Setup.SetupState.NeedsSetup(TuiEndpointController.LoadEndpointsSafe(), settings.SetupCompleted))
                {
                    _ = RunFirstRunWizardAsync();
                }
            }
            catch (Exception)
            {
                // A settings/endpoints read failure must not block startup; the user can run /setup manually.
            }
        }

        // Runs the guided first-run wizard: welcome, define an endpoint (reusing the endpoint form), validate
        // connectivity (reusing the model probe), then hand off to the composer for the first message. Records
        // SetupCompleted when the user finishes or explicitly skips, so it never nags again; a mid-wizard
        // cancel leaves the flag unset so an unconfigured user is offered it again next launch.
        private async Task RunFirstRunWizardAsync()
        {
            WideSelectModal intro = WideSelectModal.Fit(
                "Welcome to mux: set up your first endpoint now?",
                new List<string> { "Set up now", "Skip for now" });
            _Shell.App.Modals.Push(intro);
            object? introResult = await intro.Completion.ConfigureAwait(false);
            int choice = introResult is int c ? c : -1;
            if (choice != 0)
            {
                // Skipped (or dismissed): remember it so the wizard does not reappear; /setup re-runs it.
                MarkSetupComplete();
                _Shell.WriteNotice("Setup skipped: run /setup any time to configure an endpoint.");
                return;
            }

            EndpointFormModal form = new EndpointFormModal("Setup: define your first endpoint");
            _Shell.App.Modals.Push(form);
            object? formResult = await form.Completion.ConfigureAwait(false);
            if (formResult is not EndpointConfig endpoint)
            {
                _Shell.WriteNotice("Setup cancelled: run /setup any time to finish.");
                return;
            }

            EndpointConfig? saved = _Controllers.Endpoints.AddEndpoint(endpoint);
            if (saved != null) _Controllers.Endpoints.SwitchEndpoint(saved);

            if (_Context.OnValidateModel != null)
            {
                _Shell.WriteNotice($"Checking connectivity to {endpoint.Name}…");
                ModelLoadResult result;
                try
                {
                    result = await _Context.OnValidateModel(endpoint, _Shell.ShutdownToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    result = ModelLoadResult.Fail(ex.Message);
                }

                MuxBoxModal check = new MuxBoxModal("Setup: connectivity", TuiPresentation.BuildValidationLines(endpoint, result), "Enter to continue");
                _Shell.App.Modals.Push(check);
                await check.Completion.ConfigureAwait(false);
            }

            List<string> finish = new List<string>
            {
                "✓ You're all set.",
                string.Empty,
                "Type your first message in the box below and press Enter to send it.",
                "Re-run this wizard any time with /setup.",
            };
            MuxBoxModal done = new MuxBoxModal("Setup complete", finish, "Enter to start");
            _Shell.App.Modals.Push(done);
            await done.Completion.ConfigureAwait(false);

            MarkSetupComplete();
        }

        // Persists SetupCompleted = true so the wizard is not shown automatically again. Best-effort: a save
        // failure surfaces as a notice but never interrupts the session.
        private void MarkSetupComplete()
        {
            try
            {
                MuxSettings settings = SettingsLoader.LoadSettings();
                if (!settings.SetupCompleted)
                {
                    settings.SetupCompleted = true;
                    SettingsLoader.SaveSettings(settings);
                }
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Could not save setup state: " + ex.Message);
            }
        }

        #endregion
    }
}
