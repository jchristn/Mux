namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Response of <c>GET /v3.0/api/request-history/summary</c>: totals and one bucket per interval of the range.
    /// </summary>
    public class RequestHistorySummary
    {
        /// <summary>Range start, UTC.</summary>
        [JsonPropertyName("fromUtc")]
        public DateTime FromUtc { get; set; }

        /// <summary>Range end, UTC.</summary>
        [JsonPropertyName("toUtc")]
        public DateTime ToUtc { get; set; }

        /// <summary>Bucket width in minutes.</summary>
        [JsonPropertyName("bucketMinutes")]
        public int BucketMinutes { get; set; }

        /// <summary>Requests in the range.</summary>
        [JsonPropertyName("totalCount")]
        public long TotalCount { get; set; }

        /// <summary>Requests with a status below 400.</summary>
        [JsonPropertyName("totalSuccess")]
        public long TotalSuccess { get; set; }

        /// <summary>Requests with a status of 400 or above.</summary>
        [JsonPropertyName("totalFailure")]
        public long TotalFailure { get; set; }

        /// <summary>Mean duration in milliseconds over the range.</summary>
        [JsonPropertyName("averageDurationMs")]
        public double AverageDurationMs { get; set; }

        /// <summary>Every bucket of the range in order, empty ones included.</summary>
        [JsonPropertyName("buckets")]
        public List<RequestHistoryBucket> Buckets { get; set; } = new List<RequestHistoryBucket>();
    }
}
