namespace Mux.Core.Helpers
{
    using System;

    /// <summary>
    /// Creates k-sortable, prefixed identifiers with PrettyId. The length matches the identifiers Mux Cloud mints, so
    /// an id created on a machine is accepted unchanged when it syncs.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public static class IdGenerator
    {
        #region Public-Members

        /// <summary>
        /// Total identifier length including the prefix.
        /// </summary>
        public const int IdLength = 32;

        #endregion

        #region Private-Members

        private static readonly PrettyId.IdGenerator _Generator = new PrettyId.IdGenerator();
        private static readonly object _Lock = new object();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Create a new identifier.
        /// </summary>
        /// <param name="prefix">Prefix ending in an underscore, for example <c>ep_</c>.</param>
        /// <returns>Identifier of <see cref="IdLength"/> characters.</returns>
        /// <exception cref="ArgumentException"><paramref name="prefix"/> is blank.</exception>
        public static string NewId(string prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix)) throw new ArgumentException("An identifier prefix is required.", nameof(prefix));
            lock (_Lock)
            {
                return _Generator.GenerateKSortable(prefix, IdLength);
            }
        }

        /// <summary>
        /// Create a new endpoint identifier (prefix <see cref="Constants.EndpointIdPrefix"/>).
        /// </summary>
        /// <returns>The identifier.</returns>
        public static string NewEndpointId()
        {
            return NewId(Constants.EndpointIdPrefix);
        }

        #endregion
    }
}
