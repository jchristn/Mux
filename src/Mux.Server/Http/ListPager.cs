namespace Mux.Server.Http
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Describes how one collection route searches, filters by time, sorts, and pages an in-memory list, and applies a
    /// parsed <see cref="ListQuery"/> to it. Mux's collections are small files and in-memory registries, so paging
    /// happens after loading. Without <c>sortBy</c> the route's natural order is kept.
    /// <para>Thread safety: configure once, then safe to use concurrently.</para>
    /// </summary>
    /// <typeparam name="T">Item type.</typeparam>
    public sealed class ListPager<T>
    {
        #region Public-Members

        /// <summary>
        /// The fields <c>sortBy</c> accepts, in registration order.
        /// </summary>
        public IReadOnlyCollection<string> SortFields
        {
            get { return _SortKeys.Keys.ToList(); }
        }

        #endregion

        #region Private-Members

        private readonly Dictionary<string, Func<T, object?>> _SortKeys = new Dictionary<string, Func<T, object?>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Func<T, string?>> _SearchFields = new List<Func<T, string?>>();
        private Func<T, DateTime?>? _Timestamp = null;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Allow <c>sortBy</c> on a field.
        /// </summary>
        /// <param name="name">The query value, for example <c>name</c>.</param>
        /// <param name="key">Key selector; strings compare case-insensitively, nulls sort first.</param>
        /// <returns>This pager.</returns>
        public ListPager<T> Sort(string name, Func<T, object?> key)
        {
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentNullException(nameof(name));
            _SortKeys[name] = key ?? throw new ArgumentNullException(nameof(key));
            return this;
        }

        /// <summary>
        /// Include a field in the <c>q</c> text search.
        /// </summary>
        /// <param name="field">Field selector.</param>
        /// <returns>This pager.</returns>
        public ListPager<T> Search(Func<T, string?> field)
        {
            _SearchFields.Add(field ?? throw new ArgumentNullException(nameof(field)));
            return this;
        }

        /// <summary>
        /// The timestamp <c>fromUtc</c> and <c>toUtc</c> filter on. Without one those parameters are ignored.
        /// </summary>
        /// <param name="timestamp">Timestamp selector.</param>
        /// <returns>This pager.</returns>
        public ListPager<T> Timestamp(Func<T, DateTime?> timestamp)
        {
            _Timestamp = timestamp ?? throw new ArgumentNullException(nameof(timestamp));
            return this;
        }

        /// <summary>
        /// Parse the request's list query against this pager's sort fields.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>The query.</returns>
        public ListQuery Parse(HttpContextBase ctx)
        {
            return ListQueryParser.Parse(ctx, SortFields);
        }

        /// <summary>
        /// Parse the request's list query and page the items.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="source">All items, already filtered by the route's own filters.</param>
        /// <returns>The page.</returns>
        public PagedResult<T> Page(HttpContextBase ctx, IEnumerable<T> source)
        {
            return Page(source, Parse(ctx));
        }

        /// <summary>
        /// Apply a query to the items.
        /// </summary>
        /// <param name="source">All items, already filtered by the route's own filters.</param>
        /// <param name="query">The query.</param>
        /// <returns>The page.</returns>
        public PagedResult<T> Page(IEnumerable<T> source, ListQuery query)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (query == null) throw new ArgumentNullException(nameof(query));
            IEnumerable<T> items = source;
            if (!String.IsNullOrEmpty(query.Q) && _SearchFields.Count > 0)
            {
                string q = query.Q;
                items = items.Where(item => _SearchFields.Any(f => (f(item) ?? String.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
            }

            if (_Timestamp != null && (query.FromUtc.HasValue || query.ToUtc.HasValue))
            {
                Func<T, DateTime?> stamp = _Timestamp;
                items = items.Where(item =>
                {
                    DateTime? at = stamp(item);
                    if (!at.HasValue) return false;
                    if (query.FromUtc.HasValue && at.Value < query.FromUtc.Value) return false;
                    if (query.ToUtc.HasValue && at.Value >= query.ToUtc.Value) return false;
                    return true;
                });
            }

            if (query.SortBy != null && _SortKeys.TryGetValue(query.SortBy, out Func<T, object?>? key))
            {
                items = query.SortDirection == SortDirectionEnum.Descending
                    ? items.OrderByDescending(key, KeyComparer.Instance)
                    : items.OrderBy(key, KeyComparer.Instance);
            }
            else if (query.SortDirection == SortDirectionEnum.Descending)
            {
                items = items.Reverse();
            }

            List<T> all = items.ToList();
            return new PagedResult<T>
            {
                Items = all.Skip(query.Offset).Take(query.PageSize).ToList(),
                PageNumber = query.PageNumber,
                PageSize = query.PageSize,
                TotalCount = all.Count
            };
        }

        #endregion
    }
}
