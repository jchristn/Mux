namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Error body for every failed REST call: <c>{ code, message, requestId, errors? }</c> plus optional detail and the
    /// AUTHENTICATION.md denial fields. The same shape Mux Cloud returns, so one client handles both. Null members are
    /// omitted from the JSON.
    /// </summary>
    public class ErrorResponse
    {
        #region Public-Members

        /// <summary>
        /// Stable error code from <see cref="Exceptions.ErrorCodes"/>, for example <c>NotFound</c>. Never null.
        /// </summary>
        public string Code
        {
            get { return _Code; }
            set { _Code = value ?? String.Empty; }
        }

        /// <summary>
        /// English message, shown when the client has no translation. Never null.
        /// </summary>
        public string Message
        {
            get { return _Message; }
            set { _Message = value ?? String.Empty; }
        }

        /// <summary>
        /// Request id, also sent as the <c>X-Request-Id</c> header, or null outside a request.
        /// </summary>
        public string? RequestId { get; set; } = null;

        /// <summary>
        /// Per-field problems, or null.
        /// </summary>
        public List<FieldError>? Errors { get; set; } = null;

        /// <summary>
        /// The field the error is about, or null.
        /// </summary>
        public string? Field { get; set; } = null;

        /// <summary>
        /// Finer-grained stable code under <see cref="Code"/>, or null.
        /// </summary>
        public string? DetailCode { get; set; } = null;

        /// <summary>
        /// Interpolation values for the localized detail text, or null.
        /// </summary>
        public IReadOnlyDictionary<string, string>? Args { get; set; } = null;

        /// <summary>
        /// Seconds before retrying (429), or null. Matches the <c>Retry-After</c> header.
        /// </summary>
        public int? RetryAfterSeconds { get; set; } = null;

        /// <summary>
        /// Denials (403): short reason, or null.
        /// </summary>
        public string? Reason { get; set; } = null;

        /// <summary>
        /// Denials (403): the permission or setting the request needed, or null.
        /// </summary>
        public string? RequiredPermission { get; set; } = null;

        /// <summary>
        /// Denials (403): the classified request type, or null.
        /// </summary>
        public string? RequestType { get; set; } = null;

        /// <summary>
        /// Denials (403): the resource the request addressed, when known, or null.
        /// </summary>
        public string? ResourceId { get; set; } = null;

        #endregion

        #region Private-Members

        private string _Code = String.Empty;
        private string _Message = String.Empty;

        #endregion
    }
}
