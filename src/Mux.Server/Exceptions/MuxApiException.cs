namespace Mux.Server.Exceptions
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Base type for failures a route reports to its caller. Handlers throw the specific subclasses; the route wrapper
    /// maps each to an HTTP status with <see cref="Http.ErrorMapper"/> and writes an <c>ErrorResponse</c>. The message
    /// is English text with context.
    /// </summary>
    public abstract class MuxApiException : Exception
    {
        #region Public-Members

        /// <summary>
        /// Stable error code from <see cref="ErrorCodes"/>. Never null or empty.
        /// </summary>
        public string ErrorCode { get; }

        /// <summary>
        /// Request field the error is about, in its JSON or query-string spelling, or null.
        /// </summary>
        public string? Field { get; init; } = null;

        /// <summary>
        /// Finer-grained stable code under <see cref="ErrorCode"/> that clients may localize, for example <c>Required</c>,
        /// or null.
        /// </summary>
        public string? DetailCode { get; init; } = null;

        /// <summary>
        /// Values clients interpolate into the localized <see cref="DetailCode"/> text, or null.
        /// </summary>
        public IReadOnlyDictionary<string, string>? Args { get; init; } = null;

        /// <summary>
        /// Seconds the caller should wait before retrying, or null. Sent as the <c>Retry-After</c> header too.
        /// </summary>
        public int? RetryAfterSeconds { get; init; } = null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="errorCode">Stable error code; blank falls back to <see cref="ErrorCodes.InternalServerError"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        protected MuxApiException(string errorCode, string message, Exception? inner = null) : base(message, inner)
        {
            ErrorCode = String.IsNullOrWhiteSpace(errorCode) ? ErrorCodes.InternalServerError : errorCode;
        }

        #endregion
    }
}
