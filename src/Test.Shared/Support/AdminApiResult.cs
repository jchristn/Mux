namespace Test.Shared.Support
{
    using System.Text.Json;

    /// <summary>
    /// The answer to an <see cref="AdminApi"/> call.
    /// </summary>
    public sealed class AdminApiResult
    {
        /// <summary>The HTTP status.</summary>
        public int Status { get; }

        /// <summary>The parsed body.</summary>
        public JsonElement Body { get; }

        /// <summary>The raw body.</summary>
        public string Text { get; }

        /// <summary>The X-Request-Id response header.</summary>
        public string RequestId { get; }

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="status">The status.</param>
        /// <param name="body">The parsed body.</param>
        /// <param name="text">The raw body.</param>
        /// <param name="requestId">The request id header.</param>
        public AdminApiResult(int status, JsonElement body, string text, string requestId)
        {
            Status = status;
            Body = body;
            Text = text;
            RequestId = requestId;
        }
    }
}
