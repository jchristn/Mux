namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// The request conflicts with current state, for example a duplicate name or a built-in record (maps to 409).
    /// </summary>
    public class ConflictException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the default code <see cref="ErrorCodes.Conflict"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public ConflictException(string message = "The request conflicts with the current state.") : base(ErrorCodes.Conflict, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        public ConflictException(string errorCode, string message, Exception? inner = null) : base(errorCode, message, inner)
        {
        }

        #endregion
    }
}
