namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// A model provider, MCP server, or Mux Cloud failed or could not be reached (maps to 502).
    /// </summary>
    public class UpstreamException : MuxApiException
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the default code <see cref="ErrorCodes.UpstreamError"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public UpstreamException(string message = "The upstream service failed.") : base(ErrorCodes.UpstreamError, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        /// <param name="inner">Optional inner exception.</param>
        public UpstreamException(string errorCode, string message, Exception? inner = null) : base(errorCode, message, inner)
        {
        }

        #endregion
    }
}
