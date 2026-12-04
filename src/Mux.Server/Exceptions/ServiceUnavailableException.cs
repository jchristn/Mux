namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// The feature is turned off or unavailable on this host (maps to 503).
    /// </summary>
    public class ServiceUnavailableException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the default code <see cref="ErrorCodes.Unavailable"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public ServiceUnavailableException(string message = "This feature is not available.") : base(ErrorCodes.Unavailable, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        public ServiceUnavailableException(string errorCode, string message, Exception? inner = null) : base(errorCode, message, inner)
        {
        }

        #endregion
    }
}
