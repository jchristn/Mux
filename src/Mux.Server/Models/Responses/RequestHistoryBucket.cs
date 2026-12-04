namespace Mux.Server.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One time bucket of a request history summary. Every bucket in the range is returned, empty ones included.
    /// </summary>
    public class RequestHistoryBucket
    {
        /// <summary>Bucket start, UTC (inclusive).</summary>
        [JsonPropertyName("bucketStartUtc")]
        public DateTime BucketStartUtc { get; set; }

        /// <summary>Bucket end, UTC (exclusive).</summary>
        [JsonPropertyName("bucketEndUtc")]
        public DateTime BucketEndUtc { get; set; }

        /// <summary>Requests that finished with a status below 400.</summary>
        [JsonPropertyName("successCount")]
        public long SuccessCount { get; set; }

        /// <summary>Requests that finished with a status of 400 or above.</summary>
        [JsonPropertyName("failureCount")]
        public long FailureCount { get; set; }

        /// <summary>Mean duration in milliseconds; zero for an empty bucket.</summary>
        [JsonPropertyName("averageDurationMs")]
        public double AverageDurationMs { get; set; }
    }
}
