namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// The request body is larger than the route accepts (maps to 413).
    /// </summary>
    public class PayloadTooLargeException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the default code <see cref="ErrorCodes.BodyTooLarge"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public PayloadTooLargeException(string message = "The request body is too large.") : base(ErrorCodes.BodyTooLarge, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        public PayloadTooLargeException(string errorCode, string message, Exception? inner = null) : base(errorCode, message, inner)
        {
        }

        #endregion
    }
}
