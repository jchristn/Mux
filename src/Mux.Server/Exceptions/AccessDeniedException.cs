namespace Mux.Server.Exceptions
{
    using System;

    /// <summary>
    /// The caller may not perform the operation (maps to 403). Carries the AUTHENTICATION.md denial fields so a client
    /// can explain the refusal, for example a relayed tool approval while <c>cloud.allowRemoteToolApproval</c> is off.
    /// </summary>
    public class AccessDeniedException : MuxApiException
    {
        #region Public-Members

        /// <summary>
        /// Short machine-readable reason, for example <c>remote_tool_approval_disabled</c>, or null.
        /// </summary>
        public string? Reason { get; init; } = null;

        /// <summary>
        /// The permission or setting the request needed, for example <c>cloud.allowRemoteToolApproval</c>, or null.
        /// </summary>
        public string? RequiredPermission { get; init; } = null;

        /// <summary>
        /// The classified request type (the route's operation: <c>read</c>, <c>write</c>, <c>execute</c>, <c>admin</c>),
        /// or null.
        /// </summary>
        public string? RequestType { get; init; } = null;

        /// <summary>
        /// The resource the request addressed, when known, or null.
        /// </summary>
        public string? ResourceId { get; init; } = null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with the code <see cref="ErrorCodes.Forbidden"/>.
        /// </summary>
        /// <param name="message">Message with context.</param>
        public AccessDeniedException(string message = "You do not have access to this resource.") : base(ErrorCodes.Forbidden, message)
        {
        }

        /// <summary>
        /// Instantiate with a specific code.
        /// </summary>
        /// <param name="errorCode">Stable error code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">Message with context.</param>
        public AccessDeniedException(string errorCode, string message) : base(errorCode, message)
        {
        }

        #endregion
    }
}
