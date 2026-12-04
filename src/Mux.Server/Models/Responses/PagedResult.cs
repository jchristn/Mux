namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One page of a collection: <c>{ items, pageNumber, pageSize, totalCount, totalPages }</c>, the envelope every list
    /// route returns (the same shape as Mux Cloud's <c>Page&lt;T&gt;</c>).
    /// </summary>
    /// <typeparam name="T">Item type.</typeparam>
    public class PagedResult<T>
    {
        #region Public-Members

        /// <summary>
        /// The items on this page. Never null.
        /// </summary>
        public List<T> Items
        {
            get { return _Items; }
            set { _Items = value ?? new List<T>(); }
        }

        /// <summary>
        /// One-based page number.
        /// </summary>
        public int PageNumber { get; set; } = 1;

        /// <summary>
        /// Requested page size.
        /// </summary>
        public int PageSize { get; set; } = ListQuery.DefaultPageSize;

        /// <summary>
        /// Items matching the filters across all pages.
        /// </summary>
        public long TotalCount { get; set; } = 0;

        /// <summary>
        /// Pages at this page size; zero when there are no items.
        /// </summary>
        public long TotalPages
        {
            get { return PageSize <= 0 ? 0 : (TotalCount + PageSize - 1) / PageSize; }
        }

        #endregion

        #region Private-Members

        private List<T> _Items = new List<T>();

        #endregion
    }
}
