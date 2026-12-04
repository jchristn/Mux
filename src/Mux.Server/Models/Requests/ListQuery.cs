namespace Mux.Server.Models
{
    using System;

    /// <summary>
    /// The common list query every collection route accepts: <c>pageNumber</c>, <c>pageSize</c>, <c>sortBy</c>,
    /// <c>sortDir</c>, <c>fromUtc</c>, <c>toUtc</c>, and <c>q</c> (a case-insensitive text search). Routes add their own
    /// typed filters.
    /// </summary>
    public class ListQuery
    {
        #region Public-Members

        /// <summary>
        /// Default page size: 25, matching Mux Cloud.
        /// </summary>
        public const int DefaultPageSize = 25;

        /// <summary>
        /// Largest page size: 1000.
        /// </summary>
        public const int MaxPageSize = 1000;

        /// <summary>
        /// One-based page number. Default 1; values below 1 become 1.
        /// </summary>
        public int PageNumber
        {
            get { return _PageNumber; }
            set { _PageNumber = Math.Max(1, value); }
        }

        /// <summary>
        /// Page size, clamped to 1 through <see cref="MaxPageSize"/>. Default <see cref="DefaultPageSize"/>.
        /// </summary>
        public int PageSize
        {
            get { return _PageSize; }
            set { _PageSize = Math.Clamp(value, 1, MaxPageSize); }
        }

        /// <summary>
        /// Field to sort by, from the route's allowed list, or null for the route's natural order.
        /// </summary>
        public string? SortBy { get; set; } = null;

        /// <summary>
        /// Sort direction, or null for the route's default (ascending unless documented otherwise).
        /// </summary>
        public SortDirectionEnum? SortDirection { get; set; } = null;

        /// <summary>
        /// Inclusive lower time bound (UTC), or null.
        /// </summary>
        public DateTime? FromUtc { get; set; } = null;

        /// <summary>
        /// Exclusive upper time bound (UTC), or null.
        /// </summary>
        public DateTime? ToUtc { get; set; } = null;

        /// <summary>
        /// Case-insensitive search text, or null.
        /// </summary>
        public string? Q { get; set; } = null;

        /// <summary>
        /// Items to skip for this page.
        /// </summary>
        public int Offset
        {
            get { return (PageNumber - 1) * PageSize; }
        }

        #endregion

        #region Private-Members

        private int _PageNumber = 1;
        private int _PageSize = DefaultPageSize;

        #endregion
    }
}
