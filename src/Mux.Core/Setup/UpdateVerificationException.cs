namespace Mux.Core.Setup
{
    using System;

    /// <summary>
    /// Thrown when a release fails a trust check: a missing, malformed, or wrong signature, a signature from a key
    /// mux does not trust, a checksum list that names no entry for the asset, or an asset whose SHA-256 does not
    /// match. Nothing is installed when it is thrown.
    /// </summary>
    public class UpdateVerificationException : Exception
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with a message.
        /// </summary>
        /// <param name="message">What failed and why.</param>
        public UpdateVerificationException(string message) : base(message)
        {
        }

        /// <summary>
        /// Instantiate with a message and the underlying error.
        /// </summary>
        /// <param name="message">What failed and why.</param>
        /// <param name="innerException">The error that caused it.</param>
        public UpdateVerificationException(string message, Exception innerException) : base(message, innerException)
        {
        }

        #endregion
    }
}
