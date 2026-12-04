namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Localization;

    /// <summary>
    /// Plugin lifecycle hooks, prompt-submit hooks, and user-authored custom commands for the interactive shell.
    /// </summary>
    internal sealed class TuiPluginHooks
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly Mux.Core.Plugins.HookRunner _HookRunner = new Mux.Core.Plugins.HookRunner();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiPluginHooks"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiPluginHooks(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Runs the user-prompt-submit hooks synchronously and returns whether the prompt may proceed.
        /// Surfaces hook stdout as notices; a blocking hook that vetoes writes a warning and returns false.
        /// </summary>
        /// <param name="prompt">The submitted prompt.</param>
        /// <returns>True to accept the prompt; false when a hook vetoed it.</returns>
        internal bool PassesPromptSubmitHooks(string prompt)
        {
            try
            {
                string payload = System.Text.Json.JsonSerializer.Serialize(new { @event = "user-prompt-submit", prompt });
                IReadOnlyList<Mux.Core.Plugins.HookRunResult> results = _HookRunner
                    .RunAsync(_Context.PluginRegistry!, Mux.Core.Plugins.HookEventEnum.UserPromptSubmit, payload, _Context.HookWorkingDirectory, _Shell.ShutdownToken)
                    .GetAwaiter()
                    .GetResult();

                foreach (Mux.Core.Plugins.HookRunResult result in results)
                {
                    if (!string.IsNullOrEmpty(result.StdOut))
                    {
                        _Shell.WriteNotice(Loc.T("tui.plugins.hookOutput", result.HookName, result.StdOut));
                    }
                }

                if (Mux.Core.Plugins.HookRunner.WasVetoed(results))
                {
                    _Shell.WriteNotice(Loc.T("tui.plugins.promptBlocked"));
                    return false;
                }

                return true;
            }
            catch (OperationCanceledException)
            {
                return true;
            }
            catch (Exception)
            {
                // A hook failure must never wedge submission; accept the prompt.
                return true;
            }
        }

        /// <summary>
        /// Runs the hooks registered for a lifecycle event and posts their output.
        /// </summary>
        /// <param name="hookEvent">The event.</param>
        /// <param name="payload">The JSON payload passed to each hook.</param>
        /// <returns>A task that completes when every hook has run.</returns>
        internal async Task FireLifecycleHooksAsync(Mux.Core.Plugins.HookEventEnum hookEvent, string payload)
        {
            if (_Context.PluginRegistry == null)
            {
                return;
            }

            try
            {
                IReadOnlyList<Mux.Core.Plugins.HookRunResult> results = await _HookRunner
                    .RunAsync(_Context.PluginRegistry, hookEvent, payload, _Context.HookWorkingDirectory, _Shell.ShutdownToken)
                    .ConfigureAwait(false);

                foreach (Mux.Core.Plugins.HookRunResult result in results)
                {
                    if (!result.Started)
                    {
                        _Shell.PostNotice(Loc.T("tui.plugins.hookStartFailed", result.HookName, result.StdErr));
                    }
                    else if (!string.IsNullOrEmpty(result.StdOut))
                    {
                        _Shell.PostNotice(Loc.T("tui.plugins.hookOutput", result.HookName, result.StdOut));
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Runs a user-authored custom command in the background.
        /// </summary>
        /// <param name="definition">The command.</param>
        internal void RunCustomCommand(Mux.Core.Plugins.CustomCommandDefinition definition)
        {
            _Shell.WriteNotice(Loc.T("tui.plugins.commandRunning", definition.Name));
            _ = RunCustomCommandAsync(definition);
        }

        #endregion

        #region Private-Methods

        private async Task RunCustomCommandAsync(Mux.Core.Plugins.CustomCommandDefinition definition)
        {
            try
            {
                Mux.Core.Plugins.HookRunResult result = await new Mux.Core.Plugins.CustomCommandRunner()
                    .RunAsync(definition, _Context.HookWorkingDirectory, _Shell.ShutdownToken)
                    .ConfigureAwait(false);

                if (!result.Started)
                {
                    _Shell.PostNotice(Loc.T("tui.plugins.commandStartFailed", definition.Name, result.StdErr));
                    return;
                }

                if (!string.IsNullOrEmpty(result.StdOut))
                {
                    _Shell.PostNotice(result.StdOut);
                }

                if (!string.IsNullOrEmpty(result.StdErr))
                {
                    _Shell.PostNotice(result.StdErr);
                }

                if (result.ExitCode != 0)
                {
                    _Shell.PostNotice(Loc.T("tui.plugins.commandExitCode", definition.Name, result.ExitCode));
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _Shell.PostNotice(Loc.T("tui.plugins.commandFailed", definition.Name, ex.Message));
            }
        }

        #endregion
    }
}
