namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Error body of every failed <c>/v3.0</c> call and of WebSocket <c>error</c> frames: <c>{ code, message, requestId,
    /// errors? }</c> plus optional detail fields, matching Mux Cloud's contract. Null members are omitted from the JSON.
    /// Codes are the stable PascalCase values in <see cref="ErrorCodes"/>.
    /// </summary>
    public class ErrorResponse
    {
        #region Public-Members

        /// <summary>
        /// Stable error code clients localize, for example <c>NotFound</c>. Never null.
        /// </summary>
        [JsonPropertyName("code")]
        public string Code
        {
            get { return _Code; }
            set { _Code = value ?? String.Empty; }
        }

        /// <summary>
        /// English message, shown when the client has no translation. Never null.
        /// </summary>
        [JsonPropertyName("message")]
        public string Message
        {
            get { return _Message; }
            set { _Message = value ?? String.Empty; }
        }

        /// <summary>
        /// The request id, also sent as the <c>X-Request-Id</c> header, or null outside a request.
        /// </summary>
        [JsonPropertyName("requestId")]
        public string? RequestId { get; set; } = null;

        /// <summary>
        /// Per-field validation errors, or null.
        /// </summary>
        [JsonPropertyName("errors")]
        public List<FieldError>? Errors { get; set; } = null;

        /// <summary>
        /// The field the error is about, or null.
        /// </summary>
        [JsonPropertyName("field")]
        public string? Field { get; set; } = null;

        /// <summary>
        /// A finer-grained stable code under <see cref="Code"/>, or null.
        /// </summary>
        [JsonPropertyName("detailCode")]
        public string? DetailCode { get; set; } = null;

        /// <summary>
        /// Interpolation values for the localized detail text, or null.
        /// </summary>
        [JsonPropertyName("args")]
        public Dictionary<string, string>? Args { get; set; } = null;

        /// <summary>
        /// Seconds before retrying (429), or null. Matches the <c>Retry-After</c> header.
        /// </summary>
        [JsonPropertyName("retryAfterSeconds")]
        public int? RetryAfterSeconds { get; set; } = null;

        #endregion

        #region Private-Members

        private string _Code = String.Empty;
        private string _Message = String.Empty;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate an empty error.
        /// </summary>
        public ErrorResponse()
        {
        }

        /// <summary>
        /// Instantiate an error with a code and message. The request id is taken from the request being handled.
        /// </summary>
        /// <param name="code">Stable code; null becomes empty.</param>
        /// <param name="message">English message; null becomes empty.</param>
        public ErrorResponse(string code, string message)
        {
            Code = code;
            Message = message;
            RequestId = Security.RequestIdScope.Current;
        }

        #endregion
    }
}
