namespace Test.Shared.Support
{
    using System;

    /// <summary>
    /// Outcome of one run of <c>scripts/check-source.cs</c>.
    /// </summary>
    public sealed class SourceCheckResult
    {
        private string _Output = String.Empty;

        /// <summary>
        /// Process exit code: 0 no violations, 1 violations, 2 invalid arguments. -1 when the run timed out.
        /// </summary>
        public int ExitCode { get; set; } = 0;

        /// <summary>
        /// Standard output followed by standard error. Never null; setting null stores an empty string.
        /// </summary>
        public string Output
        {
            get { return _Output; }
            set { _Output = value ?? String.Empty; }
        }
    }
}
