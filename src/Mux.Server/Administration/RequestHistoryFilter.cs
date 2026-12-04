namespace Mux.Server.Administration
{
    using System;

    /// <summary>
    /// Filters for listing, summarizing, and deleting request history. Null members do not filter.
    /// </summary>
    public sealed class RequestHistoryFilter
    {
        /// <summary>HTTP method, case-insensitive.</summary>
        public string? Method { get; set; } = null;

        /// <summary>Exact status code.</summary>
        public int? StatusCode { get; set; } = null;

        /// <summary>Lowest status code, inclusive.</summary>
        public int? StatusMin { get; set; } = null;

        /// <summary>Highest status code, inclusive.</summary>
        public int? StatusMax { get; set; } = null;

        /// <summary>True keeps statuses of 400 and above; false keeps those below.</summary>
        public bool? Failed { get; set; } = null;

        /// <summary>A substring the path must contain, case-insensitive.</summary>
        public string? PathContains { get; set; } = null;

        /// <summary>The exact <c>X-Request-Id</c>.</summary>
        public string? RequestId { get; set; } = null;

        /// <summary>True keeps relayed requests; false keeps local ones.</summary>
        public bool? IsRelayed { get; set; } = null;

        /// <summary>Shortest duration in milliseconds, inclusive.</summary>
        public double? MinDurationMs { get; set; } = null;

        /// <summary>Longest duration in milliseconds, inclusive.</summary>
        public double? MaxDurationMs { get; set; } = null;

        /// <summary>Earliest time, UTC, inclusive.</summary>
        public DateTime? FromUtc { get; set; } = null;

        /// <summary>Latest time, UTC, exclusive.</summary>
        public DateTime? ToUtc { get; set; } = null;
    }
}
