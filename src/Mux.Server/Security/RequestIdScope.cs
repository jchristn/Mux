namespace Mux.Server.Security
{
    using System.Threading;

    /// <summary>
    /// Carries the current request id along the request's async flow so <see cref="Models.ApiError"/> can echo it in
    /// error bodies without every route passing it. The local server sets it synchronously in its pre-routing step,
    /// which makes the value visible to the route handler that runs after it in the same request.
    /// <para>Thread safety: backed by <see cref="AsyncLocal{T}"/>; each request flow sees its own value.</para>
    /// </summary>
    public static class RequestIdScope
    {
        #region Private-Members

        private static readonly AsyncLocal<string?> _Current = new AsyncLocal<string?>();

        #endregion

        #region Public-Members

        /// <summary>
        /// The id of the request being handled on this async flow, or null outside a request.
        /// </summary>
        public static string? Current
        {
            get => _Current.Value;
            internal set => _Current.Value = value;
        }

        #endregion
    }
}
