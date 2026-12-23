namespace Mux.Core.Verify
{
    using System;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Models;

    /// <summary>
    /// Runs the verify command for one agent run and decides whether a failure goes back to the model. The command
    /// runs only after a file-changing tool succeeded since the last verify; a failure is handed back at most
    /// <see cref="VerifySettings.MaxAttempts"/> times, after which verify stops for the rest of the run.
    /// <para>Thread safety: not thread-safe; one instance belongs to one run.</para>
    /// </summary>
    public sealed class VerifyStep
    {
        #region Private-Members

        private readonly VerifySettings _Settings;
        private readonly string _WorkingDirectory;
        private readonly ShellCommandRunner _Runner;
        private int _Attempts = 0;
        private int _HandBacks = 0;
        private bool _Exhausted = false;

        #endregion

        #region Public-Members

        /// <summary>The settings this step runs with (a private copy).</summary>
        public VerifySettings Settings => _Settings;

        /// <summary>How many times the command has run in this run.</summary>
        public int Attempts => _Attempts;

        /// <summary>How many failures were handed back to the model.</summary>
        public int HandBacks => _HandBacks;

        /// <summary>True once the hand-back limit was reached; verify does not run again in this run.</summary>
        public bool Exhausted => _Exhausted;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="VerifyStep"/> class.
        /// </summary>
        /// <param name="settings">The verify settings. Required; copied.</param>
        /// <param name="workingDirectory">The directory the command runs in. Required.</param>
        /// <param name="runner">The shell runner; null uses a new <see cref="ShellCommandRunner"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is blank.</exception>
        public VerifyStep(VerifySettings settings, string workingDirectory, ShellCommandRunner? runner = null)
        {
            ArgumentNullException.ThrowIfNull(settings);
            if (string.IsNullOrWhiteSpace(workingDirectory)) throw new ArgumentException("A working directory is required.", nameof(workingDirectory));
            _Settings = settings.Clone();
            _WorkingDirectory = workingDirectory;
            _Runner = runner ?? new ShellCommandRunner();
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Returns whether the command should run now.
        /// </summary>
        /// <param name="filesChangedSinceLastVerify">Whether a file-changing tool succeeded since the last verify.</param>
        /// <returns>True when a command is set, files changed, and the hand-back limit is not used up.</returns>
        public bool ShouldRun(bool filesChangedSinceLastVerify)
        {
            return _Settings.Enabled && filesChangedSinceLastVerify && !_Exhausted;
        }

        /// <summary>
        /// Builds the started event for the next attempt.
        /// </summary>
        /// <returns>The event.</returns>
        public VerifyStartedEvent CreateStartedEvent()
        {
            return new VerifyStartedEvent { Command = _Settings.Command ?? string.Empty, Attempt = _Attempts + 1 };
        }

        /// <summary>
        /// Runs the command once and decides what happens next.
        /// </summary>
        /// <param name="cancellationToken">Cancels the command; the process tree is killed.</param>
        /// <returns>The outcome, with the completed event and, on a hand-back, the message for the model.</returns>
        /// <exception cref="InvalidOperationException">Verify is turned off.</exception>
        /// <exception cref="OperationCanceledException">The caller cancelled.</exception>
        public async Task<VerifyOutcome> RunAsync(CancellationToken cancellationToken)
        {
            if (!_Settings.Enabled) throw new InvalidOperationException("Verify has no command configured.");
            string command = _Settings.Command!;
            _Attempts++;
            ShellCommandResult result = await _Runner.RunAsync(command, _WorkingDirectory, _Settings.TimeoutMs, _Settings.OutputBytes, cancellationToken).ConfigureAwait(false);

            string outcome;
            string? feedback = null;
            if (result.Succeeded)
            {
                outcome = VerifyCompletedEvent.OutcomePassed;
            }
            else if (_Settings.MaxAttempts == 0)
            {
                outcome = VerifyCompletedEvent.OutcomeReported;
                _Exhausted = true;
            }
            else if (_HandBacks >= _Settings.MaxAttempts)
            {
                outcome = VerifyCompletedEvent.OutcomeLimitReached;
                _Exhausted = true;
            }
            else
            {
                outcome = VerifyCompletedEvent.OutcomeHandedBack;
                _HandBacks++;
                feedback = BuildFeedback(command, result);
            }

            VerifyCompletedEvent completed = new VerifyCompletedEvent
            {
                Command = command,
                Attempt = _Attempts,
                Passed = result.Succeeded,
                ExitCode = result.ExitCode,
                TimedOut = result.TimedOut,
                DurationMs = result.DurationMs,
                Output = result.Output,
                Outcome = outcome
            };
            return new VerifyOutcome(completed, feedback);
        }

        #endregion

        #region Private-Methods

        private string BuildFeedback(string command, ShellCommandResult result)
        {
            StringBuilder text = new StringBuilder();
            text.Append("The verify command `").Append(command).Append("` failed after your changes");
            if (result.TimedOut) text.Append(" (it was killed after ").Append(_Settings.TimeoutMs).Append(" ms)");
            else if (result.StartFailed) text.Append(" (it could not start)");
            else text.Append(" (exit code ").Append(result.ExitCode).Append(')');
            text.Append(". Fix the cause, then finish your answer. This is attempt ").Append(_HandBacks).Append(" of ").Append(_Settings.MaxAttempts).Append('.');
            text.Append("\n\nOutput").Append(result.OutputTruncated ? " (last part)" : string.Empty).Append(":\n```\n");
            text.Append(result.Output.TrimEnd()).Append("\n```");
            return text.ToString();
        }

        #endregion
    }
}
