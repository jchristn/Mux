namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One page of a collection: <c>{ items, pageNumber, pageSize, totalCount, totalPages }</c>.
    /// </summary>
    /// <typeparam name="T">Item type.</typeparam>
    public class Page<T>
    {
        #region Public-Members

        /// <summary>
        /// The items on this page. Never null.
        /// </summary>
        [JsonPropertyName("items")]
        public List<T> Items
        {
            get { return _Items; }
            set { _Items = value ?? new List<T>(); }
        }

        /// <summary>
        /// The 1-based page number.
        /// </summary>
        [JsonPropertyName("pageNumber")]
        public int PageNumber { get; set; } = 1;

        /// <summary>
        /// The page size requested.
        /// </summary>
        [JsonPropertyName("pageSize")]
        public int PageSize { get; set; } = 25;

        /// <summary>
        /// The number of items matching the query across every page.
        /// </summary>
        [JsonPropertyName("totalCount")]
        public long TotalCount { get; set; } = 0;

        /// <summary>
        /// The number of pages, computed from <see cref="TotalCount"/> and <see cref="PageSize"/>.
        /// </summary>
        [JsonPropertyName("totalPages")]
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
