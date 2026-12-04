namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// The request needs an authenticated caller (maps to 401).
    /// </summary>
    public class AuthenticationRequiredException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the default code <see cref="ErrorCodes.Unauthorized"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public AuthenticationRequiredException(string message = "Authentication required. Send the API key as a bearer token or sign in at POST /v3.0/api/session.") : base(ErrorCodes.Unauthorized, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        public AuthenticationRequiredException(string errorCode, string message, Exception? inner = null) : base(errorCode, message, inner)
        {
        }

        #endregion
    }
}
