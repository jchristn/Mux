namespace Mux.Core.Pricing
{
    using System;

    /// <summary>
    /// A pricing provider could not return prices: the service answered with an error, the answer did not parse, or
    /// the request failed. A failed fetch never replaces the cached snapshot.
    /// </summary>
    public sealed class PricingProviderException : Exception
    {
        #region Public-Members

        /// <summary>A stable code: the service's own (for example <c>unknown_provider</c>), or <c>malformed</c>, <c>empty</c>, <c>network</c>, <c>timeout</c>, <c>rate_limited</c>, <c>http_error</c>, or <c>unknown_source</c>. Never null.</summary>
        public string Code { get; }

        /// <summary>The HTTP status, or null when no answer arrived.</summary>
        public int? StatusCode { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingProviderException"/> class.
        /// </summary>
        /// <param name="code">The stable code. Null becomes <c>error</c>.</param>
        /// <param name="message">What went wrong, with context.</param>
        /// <param name="statusCode">The HTTP status, or null.</param>
        /// <param name="inner">The underlying exception, or null.</param>
        public PricingProviderException(string code, string message, int? statusCode = null, Exception? inner = null) : base(message, inner)
        {
            Code = String.IsNullOrWhiteSpace(code) ? "error" : code;
            StatusCode = statusCode;
        }

        #endregion
    }
}
