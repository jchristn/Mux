namespace Mux.Server.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One security-relevant event recorded by the local server (<c>/v3.0/api/audit</c>): sign-ins and sign-outs,
    /// failed authentication and denials, key and settings changes, restarts, Mux Cloud sign-in and sign-out, and
    /// endpoint sync changes. Records carry names and ids, never secrets or setting values.
    /// </summary>
    public class AuditRecord
    {
        /// <summary>The record id (<c>aud_</c> PrettyId).</summary>
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        /// <summary>The event type, one of <c>Mux.Server.Administration.AuditEventTypes</c>, for example <c>auth.sign_in</c>.</summary>
        [JsonPropertyName("eventType")]
        public string EventType { get; set; } = string.Empty;

        /// <summary><c>success</c>, <c>failure</c>, or <c>denied</c>.</summary>
        [JsonPropertyName("result")]
        public string Result { get; set; } = string.Empty;

        /// <summary>A short stable reason for failures and denials, for example <c>invalid_credential</c>; empty on success.</summary>
        [JsonPropertyName("reason")]
        public string Reason { get; set; } = string.Empty;

        /// <summary>The request id the event belongs to, or empty.</summary>
        [JsonPropertyName("requestId")]
        public string RequestId { get; set; } = string.Empty;

        /// <summary>The W3C trace id of the request, or empty.</summary>
        [JsonPropertyName("traceId")]
        public string TraceId { get; set; } = string.Empty;

        /// <summary>Who acted: <c>local-user</c> for an authenticated caller, <c>anonymous</c> otherwise.</summary>
        [JsonPropertyName("principal")]
        public string Principal { get; set; } = string.Empty;

        /// <summary>The scheme that authenticated the caller: <c>bearer</c>, <c>session</c>, <c>ticket</c>, or <c>none</c>.</summary>
        [JsonPropertyName("authScheme")]
        public string AuthScheme { get; set; } = string.Empty;

        /// <summary>Whether the request came through the Mux Cloud relay.</summary>
        [JsonPropertyName("isRelayed")]
        public bool IsRelayed { get; set; }

        /// <summary>The HTTP method, or empty for events outside a request.</summary>
        [JsonPropertyName("method")]
        public string Method { get; set; } = string.Empty;

        /// <summary>The request path without the query string, or empty.</summary>
        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>The TCP peer address, or empty.</summary>
        [JsonPropertyName("sourceIp")]
        public string SourceIp { get; set; } = string.Empty;

        /// <summary>The response status code, or zero.</summary>
        [JsonPropertyName("statusCode")]
        public int StatusCode { get; set; }

        /// <summary>What the event is about, for example <c>settings</c>, <c>server</c>, or an endpoint id; empty when none.</summary>
        [JsonPropertyName("resource")]
        public string Resource { get; set; } = string.Empty;

        /// <summary>Non-secret detail, for example the comma-separated setting paths that changed; empty when none.</summary>
        [JsonPropertyName("detail")]
        public string Detail { get; set; } = string.Empty;

        /// <summary>When the event happened, UTC.</summary>
        [JsonPropertyName("createdUtc")]
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    }
}
