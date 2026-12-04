namespace Mux.Server.Http
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Compares sort keys for <see cref="ListPager{T}"/>: nulls first, strings case-insensitively, everything else
    /// through <see cref="Comparer{T}.Default"/>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public sealed class KeyComparer : IComparer<object?>
    {
        #region Public-Members

        /// <summary>
        /// The shared instance.
        /// </summary>
        public static readonly KeyComparer Instance = new KeyComparer();

        #endregion

        #region Public-Methods

        /// <inheritdoc />
        public int Compare(object? x, object? y)
        {
            if (x == null) return y == null ? 0 : -1;
            if (y == null) return 1;
            if (x is string a && y is string b) return String.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            return Comparer<object>.Default.Compare(x, y);
        }

        #endregion
    }
}
