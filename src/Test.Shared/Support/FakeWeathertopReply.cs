namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One scripted answer of <see cref="FakeWeathertopServer"/>: a status, a body, optional headers, and an optional
    /// delay before answering.
    /// </summary>
    public sealed class FakeWeathertopReply
    {
        /// <summary>HTTP status. Default 200.</summary>
        public int Status { get; set; } = 200;

        /// <summary>Response body. Default empty.</summary>
        public string Body { get; set; } = string.Empty;

        /// <summary>Content type. Default <c>application/json</c>.</summary>
        public string ContentType { get; set; } = "application/json";

        /// <summary>Extra response headers.</summary>
        public Dictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>How long to wait before answering. Default zero.</summary>
        public TimeSpan Delay { get; set; } = TimeSpan.Zero;

        /// <summary>
        /// A 200 JSON reply.
        /// </summary>
        /// <param name="body">The body.</param>
        /// <returns>The reply.</returns>
        public static FakeWeathertopReply Json(string body)
        {
            return new FakeWeathertopReply { Body = body ?? string.Empty };
        }

        /// <summary>
        /// A problem+json reply in Weathertop's shape.
        /// </summary>
        /// <param name="status">The status.</param>
        /// <param name="code">The stable error code.</param>
        /// <param name="detail">The detail text.</param>
        /// <returns>The reply.</returns>
        public static FakeWeathertopReply Problem(int status, string code, string detail)
        {
            string body = "{\"type\":\"about:blank\",\"title\":\"" + code + "\",\"status\":" + status + ",\"detail\":\"" + detail + "\",\"code\":\"" + code + "\"}";
            return new FakeWeathertopReply { Status = status, Body = body, ContentType = "application/problem+json" };
        }

        /// <summary>
        /// A 429 reply with a <c>Retry-After</c> header.
        /// </summary>
        /// <param name="retryAfter">The header value (seconds or an HTTP date), or null to omit it.</param>
        /// <returns>The reply.</returns>
        public static FakeWeathertopReply RateLimited(string? retryAfter)
        {
            FakeWeathertopReply reply = Problem(429, "rate_limited", "Too many requests.");
            if (retryAfter != null) reply.Headers["Retry-After"] = retryAfter;
            return reply;
        }
    }
}
