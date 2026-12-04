namespace Test.Shared.Support
{
    using System;

    /// <summary>
    /// The exit code and combined output of a child process a suite ran.
    /// </summary>
    public sealed class ProcessOutcome
    {
        #region Public-Members

        /// <summary>
        /// The exit code; -1 when the process timed out.
        /// </summary>
        public int ExitCode { get; }

        /// <summary>
        /// Standard output followed by standard error. Never null.
        /// </summary>
        public string Output { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate an outcome.
        /// </summary>
        /// <param name="exitCode">The exit code.</param>
        /// <param name="output">The output; null is stored as empty.</param>
        public ProcessOutcome(int exitCode, string? output)
        {
            ExitCode = exitCode;
            Output = output ?? String.Empty;
        }

        #endregion
    }
}
