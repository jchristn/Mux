namespace Test.Shared.Support
{
    /// <summary>
    /// The outcome of running a command in process: its exit code and what it wrote to standard output and error.
    /// </summary>
    public sealed class CliRunResult
    {
        /// <summary>
        /// The exit code.
        /// </summary>
        public int Exit { get; }

        /// <summary>
        /// Standard output. Never null.
        /// </summary>
        public string Output { get; }

        /// <summary>
        /// Standard error. Never null.
        /// </summary>
        public string Error { get; }

        /// <summary>
        /// Create the result.
        /// </summary>
        /// <param name="exit">The exit code.</param>
        /// <param name="output">Standard output.</param>
        /// <param name="error">Standard error.</param>
        public CliRunResult(int exit, string output, string error)
        {
            Exit = exit;
            Output = output ?? string.Empty;
            Error = error ?? string.Empty;
        }
    }
}
