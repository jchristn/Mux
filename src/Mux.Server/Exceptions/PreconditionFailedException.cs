namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// The record changed since the revision the caller named in <c>If-Match</c> (maps to 412).
    /// </summary>
    public class PreconditionFailedException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the default code <see cref="ErrorCodes.PreconditionFailed"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public PreconditionFailedException(string message = "The record changed since the revision named in If-Match. Read it again and retry.") : base(ErrorCodes.PreconditionFailed, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        public PreconditionFailedException(string errorCode, string message, Exception? inner = null) : base(errorCode, message, inner)
        {
        }

        #endregion
    }
}
