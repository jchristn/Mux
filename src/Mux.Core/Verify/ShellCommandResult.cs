namespace Mux.Core.Verify
{
    using System;

    /// <summary>
    /// The result of one shell command run by <see cref="ShellCommandRunner"/>.
    /// <para>Thread safety: immutable once constructed.</para>
    /// </summary>
    public sealed class ShellCommandResult
    {
        #region Private-Members

        private readonly string _Output;

        #endregion

        #region Public-Members

        /// <summary>The process exit code, or -1 when the command timed out or could not start.</summary>
        public int ExitCode { get; }

        /// <summary>True when the command was killed because it ran past its timeout.</summary>
        public bool TimedOut { get; }

        /// <summary>True when the process could not be started (for example the shell is missing).</summary>
        public bool StartFailed { get; }

        /// <summary>The combined stdout and stderr, trimmed from the front to the configured limit. Never null.</summary>
        public string Output => _Output;

        /// <summary>True when output was dropped from the front to stay within the limit.</summary>
        public bool OutputTruncated { get; }

        /// <summary>How long the command ran, in milliseconds. Never negative.</summary>
        public long DurationMs { get; }

        /// <summary>True when the command exited with code 0 and did not time out.</summary>
        public bool Succeeded => !TimedOut && !StartFailed && ExitCode == 0;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ShellCommandResult"/> class.
        /// </summary>
        /// <param name="exitCode">The exit code, or -1.</param>
        /// <param name="timedOut">Whether the command timed out.</param>
        /// <param name="startFailed">Whether the process could not start.</param>
        /// <param name="output">The captured output. Null is stored as empty.</param>
        /// <param name="outputTruncated">Whether output was trimmed.</param>
        /// <param name="durationMs">The run time in milliseconds; negative values are stored as 0.</param>
        public ShellCommandResult(int exitCode, bool timedOut, bool startFailed, string? output, bool outputTruncated, long durationMs)
        {
            ExitCode = exitCode;
            TimedOut = timedOut;
            StartFailed = startFailed;
            _Output = output ?? string.Empty;
            OutputTruncated = outputTruncated;
            DurationMs = Math.Max(0, durationMs);
        }

        #endregion
    }
}
