namespace Mux.Server.Exceptions
{
    /// <summary>
    /// Stable error codes carried in <c>ErrorResponse.code</c>. Clients localize these; the message is English fallback
    /// text. Codes are PascalCase, match Mux Cloud's <c>ErrorCodes</c> where both products have the same failure, and
    /// never change meaning once published.
    /// </summary>
    public static class ErrorCodes
    {
        #region Public-Members

        /// <summary>
        /// The request is malformed or a value is invalid (400).
        /// </summary>
        public const string BadRequest = "BadRequest";

        /// <summary>
        /// 400: several fields are invalid; each is listed in <c>errors</c>.
        /// </summary>
        public const string ValidationFailed = "ValidationFailed";

        /// <summary>
        /// 400: the <c>Host</c> header does not name this server (DNS rebinding defense).
        /// </summary>
        public const string InvalidHost = "InvalidHost";

        /// <summary>
        /// The request needs an authenticated caller (401).
        /// </summary>
        public const string Unauthorized = "Unauthorized";

        /// <summary>
        /// The caller may not perform the operation (403).
        /// </summary>
        public const string Forbidden = "Forbidden";

        /// <summary>
        /// 403: a browser request came from an origin this server does not accept.
        /// </summary>
        public const string OriginNotAllowed = "OriginNotAllowed";

        /// <summary>
        /// The resource does not exist (404).
        /// </summary>
        public const string NotFound = "NotFound";

        /// <summary>
        /// The request conflicts with current state, for example a duplicate name (409).
        /// </summary>
        public const string Conflict = "Conflict";

        /// <summary>
        /// 409: the record is built in and cannot be changed or deleted.
        /// </summary>
        public const string ProtectedRecord = "ProtectedRecord";

        /// <summary>
        /// The record changed since the revision named in <c>If-Match</c> (412).
        /// </summary>
        public const string PreconditionFailed = "PreconditionFailed";

        /// <summary>
        /// The request body is too large (413).
        /// </summary>
        public const string BodyTooLarge = "BodyTooLarge";

        /// <summary>
        /// The client is too old for this server (426). Sent in the 2.x shape to <c>/v1.0</c> requests (D27).
        /// </summary>
        public const string ClientUpgradeRequired = "ClientUpgradeRequired";

        /// <summary>
        /// Too many attempts; retry after the <c>Retry-After</c> interval (429).
        /// </summary>
        public const string TooManyAttempts = "TooManyAttempts";

        /// <summary>
        /// An unexpected server error (500).
        /// </summary>
        public const string InternalServerError = "InternalServerError";

        /// <summary>
        /// A model provider, MCP server, or Mux Cloud returned an error or could not be reached (502).
        /// </summary>
        public const string UpstreamError = "UpstreamError";

        /// <summary>
        /// The feature is turned off or not available on this host (503).
        /// </summary>
        public const string Unavailable = "Unavailable";

        /// <summary>
        /// No host can restart the server (<c>POST /v3.0/api/restart</c>, 409).
        /// </summary>
        public const string RestartUnavailable = "RestartUnavailable";

        /// <summary>
        /// <c>settings.json</c> could not be written (409).
        /// </summary>
        public const string SettingsNotWritable = "SettingsNotWritable";

        #endregion
    }
}
