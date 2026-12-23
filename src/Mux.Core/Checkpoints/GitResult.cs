namespace Mux.Core.Checkpoints
{
    /// <summary>
    /// The exit code and captured output of one git invocation by <see cref="GitCheckpointService"/>.
    /// </summary>
    internal readonly struct GitResult
    {
        /// <summary>
        /// Create a result.
        /// </summary>
        /// <param name="exitCode">The process exit code.</param>
        /// <param name="stdOut">Standard output; null becomes empty.</param>
        /// <param name="stdErr">Standard error; null becomes empty.</param>
        public GitResult(int exitCode, string stdOut, string stdErr)
        {
            ExitCode = exitCode;
            StdOut = stdOut ?? string.Empty;
            StdErr = stdErr ?? string.Empty;
        }

        /// <summary>
        /// The process exit code; 0 is success.
        /// </summary>
        public int ExitCode { get; }

        /// <summary>
        /// Standard output. Never null.
        /// </summary>
        public string StdOut { get; }

        /// <summary>
        /// Standard error. Never null.
        /// </summary>
        public string StdErr { get; }
    }
}
