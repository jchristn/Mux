namespace Mux.Server.Models
{
    /// <summary>
    /// Stable error codes carried in <see cref="ErrorResponse.Code"/> and in WebSocket <c>error</c> frames. Codes are
    /// PascalCase, match Mux Cloud's where the meaning is the same, and never change meaning once published.
    /// </summary>
    public static class ErrorCodes
    {
        #region Public-Members

        /// <summary>The request is malformed or a value is invalid (400).</summary>
        public const string BadRequest = "BadRequest";

        /// <summary>Several fields are invalid; each is listed in <c>errors</c> (400).</summary>
        public const string ValidationFailed = "ValidationFailed";

        /// <summary>The request needs a valid credential (401, and WebSocket close 1008).</summary>
        public const string Unauthorized = "Unauthorized";

        /// <summary>The caller may not perform the operation (403).</summary>
        public const string Forbidden = "Forbidden";

        /// <summary>The resource does not exist (404).</summary>
        public const string NotFound = "NotFound";

        /// <summary>The request conflicts with current state (409).</summary>
        public const string Conflict = "Conflict";

        /// <summary>The host cannot restart the server (409).</summary>
        public const string RestartUnavailable = "RestartUnavailable";

        /// <summary>The settings file could not be written (409).</summary>
        public const string SettingsNotWritable = "SettingsNotWritable";

        /// <summary>Too many failed authentication attempts; retry after the <c>Retry-After</c> interval (429).</summary>
        public const string TooManyRequests = "TooManyRequests";

        /// <summary>An unexpected server error (500).</summary>
        public const string InternalServerError = "InternalServerError";

        #endregion
    }
}
