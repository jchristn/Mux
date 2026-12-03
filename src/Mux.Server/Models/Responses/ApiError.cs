namespace Mux.Server.Models
{
    /// <summary>
    /// Standard error envelope.
    /// </summary>
    public class ApiError
    {
        /// <summary>Short machine-readable error code.</summary>
        public string Error { get; set; } = string.Empty;

        /// <summary>Human-readable message.</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>The id of the request that failed, also sent as the <c>X-Request-Id</c> response header. Taken from
        /// the request being handled when the error is created; null (and omitted from JSON) outside a request.</summary>
        public string? RequestId { get; set; } = Security.RequestIdScope.Current;

        /// <summary>Create an error envelope.</summary>
        /// <param name="error">Error code.</param>
        /// <param name="message">Message.</param>
        public ApiError(string error, string message)
        {
            Error = error;
            Message = message;
        }
    }
}
