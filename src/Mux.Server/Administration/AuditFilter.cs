namespace Mux.Server.Administration
{
    using System;

    /// <summary>
    /// Filters for listing and deleting audit records. Null members do not filter.
    /// </summary>
    public sealed class AuditFilter
    {
        /// <summary>The exact event type, or a prefix ending in <c>.</c> (for example <c>auth.</c>).</summary>
        public string? EventType { get; set; } = null;

        /// <summary><c>success</c>, <c>failure</c>, or <c>denied</c>.</summary>
        public string? Result { get; set; } = null;

        /// <summary>The exact source address.</summary>
        public string? SourceIp { get; set; } = null;

        /// <summary>The exact request id.</summary>
        public string? RequestId { get; set; } = null;

        /// <summary>True keeps relayed events; false keeps local ones.</summary>
        public bool? IsRelayed { get; set; } = null;

        /// <summary>Earliest time, UTC, inclusive.</summary>
        public DateTime? FromUtc { get; set; } = null;

        /// <summary>Latest time, UTC, exclusive. Delete-by-filter also accepts it as <c>olderThanUtc</c>.</summary>
        public DateTime? ToUtc { get; set; } = null;
    }
}
