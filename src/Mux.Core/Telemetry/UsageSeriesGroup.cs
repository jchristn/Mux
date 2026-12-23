namespace Mux.Core.Telemetry
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One series while <see cref="UsageQueryService"/> splits usage over time: its key, whether it folds the values
    /// past the top N into "Other", and the aggregate rows it covers. Immutable after construction.
    /// </summary>
    internal sealed class UsageSeriesGroup
    {
        /// <summary>
        /// Create a group.
        /// </summary>
        /// <param name="key">The series key.</param>
        /// <param name="isOther">True for the folded "Other" series.</param>
        /// <param name="rows">The aggregate rows in the series.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> or <paramref name="rows"/> is null.</exception>
        public UsageSeriesGroup(string key, bool isOther, List<UsageAggregateRow> rows)
        {
            Key = key ?? throw new ArgumentNullException(nameof(key));
            IsOther = isOther;
            Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        }

        /// <summary>
        /// The series key. Never null.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// True for the folded "Other" series.
        /// </summary>
        public bool IsOther { get; }

        /// <summary>
        /// The aggregate rows in the series. Never null.
        /// </summary>
        public List<UsageAggregateRow> Rows { get; }
    }
}
