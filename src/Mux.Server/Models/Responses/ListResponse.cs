namespace Mux.Server.Models
{
    using System;
    using System.Collections.Generic;
    using Mux.Server.Http;
    using WatsonWebserver.Core;

    /// <summary>
    /// A whole collection a handler returns; the route layer sends it as one <see cref="PagedResult{T}"/> page chosen by
    /// the request's <c>pageNumber</c> and <c>pageSize</c> (default 25, at most 1000). A series (for example a usage time
    /// series, whose buckets are one chart rather than records) can default to the whole list instead.
    /// </summary>
    /// <typeparam name="T">Item type.</typeparam>
    public class ListResponse<T> : IPageable
    {
        /// <summary>The items.</summary>
        public List<T> Items { get; set; } = new List<T>();

        /// <summary>Item count.</summary>
        public int Count { get; set; } = 0;

        /// <summary>
        /// When true, a request without <c>pageSize</c> gets every item on one page (up to 1000) instead of 25.
        /// Default false.
        /// </summary>
        public bool WholeByDefault { get; set; } = false;

        /// <summary>Wrap a list.</summary>
        /// <param name="items">Items.</param>
        public ListResponse(List<T> items)
        {
            Items = items ?? new List<T>();
            Count = Items.Count;
        }

        /// <summary>Wrap a list.</summary>
        /// <param name="items">Items.</param>
        /// <param name="wholeByDefault">See <see cref="WholeByDefault"/>.</param>
        public ListResponse(List<T> items, bool wholeByDefault) : this(items)
        {
            WholeByDefault = wholeByDefault;
        }

        /// <inheritdoc />
        public object ToPage(HttpContextBase ctx)
        {
            ListPager<T> pager = new ListPager<T>();
            ListQuery query = pager.Parse(ctx);
            if (WholeByDefault && Api.Query(ctx, "pageSize") == null) query.PageSize = Math.Max(1, Items.Count);
            return pager.Page(Items, query);
        }
    }
}
