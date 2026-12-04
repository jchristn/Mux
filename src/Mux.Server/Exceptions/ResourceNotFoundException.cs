namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// The addressed resource does not exist (maps to 404).
    /// </summary>
    public class ResourceNotFoundException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the default code <see cref="ErrorCodes.NotFound"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public ResourceNotFoundException(string message = "The resource was not found.") : base(ErrorCodes.NotFound, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        public ResourceNotFoundException(string errorCode, string message, Exception? inner = null) : base(errorCode, message, inner)
        {
        }

        #endregion
    }
}
