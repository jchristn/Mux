namespace Test.Shared.Suites.Verify
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Verify;

    /// <summary>
    /// A <see cref="ShellCommandRunner"/> that returns scripted results in order and records each call.
    /// </summary>
    public sealed class FakeShellCommandRunner : ShellCommandRunner
    {
        #region Private-Members

        private readonly Queue<ShellCommandResult> _Results = new Queue<ShellCommandResult>();

        #endregion

        #region Public-Members

        /// <summary>The commands run, in order.</summary>
        public List<string> Commands { get; } = new List<string>();

        /// <summary>The working directories used, in order.</summary>
        public List<string> WorkingDirectories { get; } = new List<string>();

        /// <summary>The timeouts passed, in order.</summary>
        public List<int> Timeouts { get; } = new List<int>();

        /// <summary>The output limits passed, in order.</summary>
        public List<int> OutputLimits { get; } = new List<int>();

        #endregion

        #region Public-Methods

        /// <summary>Queues a result.</summary>
        /// <param name="result">The result to return next.</param>
        /// <returns>This runner.</returns>
        public FakeShellCommandRunner Then(ShellCommandResult result)
        {
            _Results.Enqueue(result);
            return this;
        }

        /// <summary>Queues a passing result.</summary>
        /// <returns>This runner.</returns>
        public FakeShellCommandRunner ThenPass()
        {
            return Then(new ShellCommandResult(0, false, false, "ok", false, 5));
        }

        /// <summary>Queues a failing result with the given exit code and output.</summary>
        /// <param name="exitCode">The exit code.</param>
        /// <param name="output">The output.</param>
        /// <returns>This runner.</returns>
        public FakeShellCommandRunner ThenFail(int exitCode, string output)
        {
            return Then(new ShellCommandResult(exitCode, false, false, output, false, 5));
        }

        /// <inheritdoc/>
        public override Task<ShellCommandResult> RunAsync(string command, string workingDirectory, int timeoutMs, int maxOutputChars, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Commands.Add(command);
            WorkingDirectories.Add(workingDirectory);
            Timeouts.Add(timeoutMs);
            OutputLimits.Add(maxOutputChars);
            ShellCommandResult result = _Results.Count > 0 ? _Results.Dequeue() : new ShellCommandResult(0, false, false, "default pass", false, 1);
            return Task.FromResult(result);
        }

        #endregion
    }
}
