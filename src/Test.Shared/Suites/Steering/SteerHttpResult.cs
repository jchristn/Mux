namespace Test.Shared.Suites.Steering
{
    /// <summary>
    /// The answer to a steer request in a test: status code and body.
    /// </summary>
    public sealed class SteerHttpResult
    {
        #region Public-Members

        /// <summary>The HTTP status code.</summary>
        public int Status { get; }

        /// <summary>The response body.</summary>
        public string Body { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="status">The HTTP status code.</param>
        /// <param name="body">The response body; null becomes empty.</param>
        public SteerHttpResult(int status, string? body)
        {
            Status = status;
            Body = body ?? string.Empty;
        }

        #endregion
    }
}
