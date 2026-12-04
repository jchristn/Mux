namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// Too many attempts from this source (maps to 429 with <c>Retry-After</c>).
    /// </summary>
    public class RateLimitedException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="retryAfterSeconds">Seconds until the source may try again; values below 1 become 1.</param>
        /// <param name="message">Optional message; null uses a default that names the wait.</param>
        public RateLimitedException(int retryAfterSeconds, string? message = null)
            : base(ErrorCodes.TooManyAttempts, message ?? ("Too many failed authentication attempts from this address. Retry after " + Math.Max(1, retryAfterSeconds) + " seconds."))
        {
            RetryAfterSeconds = Math.Max(1, retryAfterSeconds);
        }

        #endregion
    }
}
