namespace Mux.Server.Administration
{
    using System;

    /// <summary>
    /// Paging and sorting for a list route: <c>pageNumber</c> (1-based), <c>pageSize</c> (1-1000, default 25),
    /// <c>sortBy</c>, and <c>sortDir</c> (<c>asc</c> or <c>desc</c>, default <c>desc</c>). Time ranges live on the
    /// typed filter objects.
    /// </summary>
    public sealed class ListQuery
    {
        #region Public-Members

        /// <summary>
        /// The 1-based page number. Values below 1 become 1. Defaults to 1.
        /// </summary>
        public int PageNumber
        {
            get { return _PageNumber; }
            set { _PageNumber = Math.Max(1, value); }
        }

        /// <summary>
        /// The page size. Clamped to 1-1000. Defaults to 25.
        /// </summary>
        public int PageSize
        {
            get { return _PageSize; }
            set { _PageSize = Math.Clamp(value, 1, 1000); }
        }

        /// <summary>
        /// The sort field (validated by the route against its allowed list), or null for the route's default.
        /// </summary>
        public string? SortBy { get; set; } = null;

        /// <summary>
        /// Whether to sort descending. Defaults to true (newest first).
        /// </summary>
        public bool Descending { get; set; } = true;

        /// <summary>
        /// The number of rows to skip.
        /// </summary>
        public int Offset
        {
            get { return (int)Math.Min(Int32.MaxValue, ((long)PageNumber - 1) * PageSize); }
        }

        #endregion

        #region Private-Members

        private int _PageNumber = 1;
        private int _PageSize = 25;

        #endregion
    }
}
