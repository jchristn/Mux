namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One recorded call to the local server (<c>/v3.0/api/request-history</c>). Headers that carry credentials read
    /// <c>(redacted)</c>; the bodies of routes that carry secrets or conversation content are never stored
    /// (<see cref="BodiesExcluded"/>). List responses omit headers and bodies (null); read one entry for them.
    /// </summary>
    public class RequestHistoryEntry
    {
        /// <summary>The entry id (<c>rqh_</c> PrettyId).</summary>
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        /// <summary>The request's <c>X-Request-Id</c>.</summary>
        [JsonPropertyName("requestId")]
        public string RequestId { get; set; } = string.Empty;

        /// <summary>The HTTP method.</summary>
        [JsonPropertyName("method")]
        public string Method { get; set; } = string.Empty;

        /// <summary>The path without the query string.</summary>
        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>The query string without the leading <c>?</c>, with credential parameters redacted. Empty when none.</summary>
        [JsonPropertyName("query")]
        public string Query { get; set; } = string.Empty;

        /// <summary>The response status code.</summary>
        [JsonPropertyName("statusCode")]
        public int StatusCode { get; set; }

        /// <summary>Server time from routing to the end of the response, in milliseconds.</summary>
        [JsonPropertyName("durationMs")]
        public double DurationMs { get; set; }

        /// <summary>The request body length in bytes (recorded even when the body is not).</summary>
        [JsonPropertyName("requestBytes")]
        public long RequestBytes { get; set; }

        /// <summary>The response body length in bytes when known (zero for streamed responses).</summary>
        [JsonPropertyName("responseBytes")]
        public long ResponseBytes { get; set; }

        /// <summary>The TCP peer address.</summary>
        [JsonPropertyName("sourceIp")]
        public string SourceIp { get; set; } = string.Empty;

        /// <summary>The <c>User-Agent</c> header, or empty.</summary>
        [JsonPropertyName("userAgent")]
        public string UserAgent { get; set; } = string.Empty;

        /// <summary>How the request authenticated: <c>bearer</c>, <c>session</c>, <c>ticket</c>, or <c>none</c>.</summary>
        [JsonPropertyName("authScheme")]
        public string AuthScheme { get; set; } = string.Empty;

        /// <summary>Whether the request came through the Mux Cloud relay (<c>X-Mux-Relay</c>).</summary>
        [JsonPropertyName("isRelayed")]
        public bool IsRelayed { get; set; }

        /// <summary>Request headers with credentials redacted; null in list responses.</summary>
        [JsonPropertyName("requestHeaders")]
        public Dictionary<string, string>? RequestHeaders { get; set; }

        /// <summary>Response headers with credentials redacted; null in list responses.</summary>
        [JsonPropertyName("responseHeaders")]
        public Dictionary<string, string>? ResponseHeaders { get; set; }

        /// <summary>The request body, truncated to <c>rest.requestHistory.maxBodyBytes</c>; null in list responses.</summary>
        [JsonPropertyName("requestBody")]
        public string? RequestBody { get; set; }

        /// <summary>The response body, truncated to <c>rest.requestHistory.maxBodyBytes</c>; null in list responses.</summary>
        [JsonPropertyName("responseBody")]
        public string? ResponseBody { get; set; }

        /// <summary>Whether the stored request body was cut short.</summary>
        [JsonPropertyName("requestBodyTruncated")]
        public bool RequestBodyTruncated { get; set; }

        /// <summary>Whether the stored response body was cut short.</summary>
        [JsonPropertyName("responseBodyTruncated")]
        public bool ResponseBodyTruncated { get; set; }

        /// <summary>Whether the route's bodies are never stored (secrets or conversation content); only lengths are kept.</summary>
        [JsonPropertyName("bodiesExcluded")]
        public bool BodiesExcluded { get; set; }

        /// <summary>When the request finished, UTC.</summary>
        [JsonPropertyName("createdUtc")]
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    }
}
