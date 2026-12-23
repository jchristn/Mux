namespace Mux.Core.Setup
{
    using System;

    /// <summary>
    /// Thrown when the release feed cannot be read: the network is down, the server answered with an error, the
    /// latest release could not be found, or a file was larger than allowed. Nothing is installed when it is thrown.
    /// </summary>
    public class UpdateFeedException : Exception
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with a message.
        /// </summary>
        /// <param name="message">What failed.</param>
        public UpdateFeedException(string message) : base(message)
        {
        }

        /// <summary>
        /// Instantiate with a message and the underlying error.
        /// </summary>
        /// <param name="message">What failed.</param>
        /// <param name="innerException">The error that caused it.</param>
        public UpdateFeedException(string message, Exception innerException) : base(message, innerException)
        {
        }

        #endregion
    }
}
