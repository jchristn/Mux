namespace Mux.Core.Llm
{
    using System;

    /// <summary>
    /// When and how long to wait before repeating an LLM request that failed in transport. Stateless and thread safe.
    /// </summary>
    internal static class LlmRetryPolicy
    {
        /// <summary>The number of retries after a first failed attempt: 3.</summary>
        internal const int MaxRetries = 3;

        /// <summary>
        /// Whether a failed response never reached the endpoint.
        /// </summary>
        /// <param name="statusCode">The response's HTTP status, or null when there was none.</param>
        /// <returns>True for a transport failure; false when the endpoint answered.</returns>
        internal static bool IsTransportFailure(int? statusCode)
        {
            // A transport-level failure (connection refused, reset, DNS, TLS) carries no HTTP status;
            // an HTTP error status (4xx/5xx) is a definitive answer from the endpoint, not transient.
            return !statusCode.HasValue || statusCode.Value == 0;
        }

        /// <summary>
        /// The delay before a retry.
        /// </summary>
        /// <param name="attempt">The number of retries already made, from 0.</param>
        /// <returns>The delay: 100 ms doubling per retry, at most 500 ms.</returns>
        internal static TimeSpan RetryBackoff(int attempt)
        {
            // Exponential backoff (100ms, 200ms, 400ms, ...) capped at 500ms. Enough to ride out a
            // transient connection refusal or reset (a momentarily saturated loopback listener under
            // load, or a local model still warming) without materially delaying feedback from an
            // endpoint that is genuinely unreachable.
            int shift = Math.Min(attempt, 3);
            int milliseconds = Math.Min(100 * (1 << shift), 500);
            return TimeSpan.FromMilliseconds(milliseconds);
        }
    }
}
