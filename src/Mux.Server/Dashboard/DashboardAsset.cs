namespace Mux.Server.Dashboard
{
    using System;

    /// <summary>
    /// One response the dashboard file handler sends: the bytes, their content type, the cache policy, and the status.
    /// <para>Thread safety: immutable once built; safe to share.</para>
    /// </summary>
    public sealed class DashboardAsset
    {
        #region Public-Members

        /// <summary>
        /// The HTTP status code: 200 for a file or the application page, 404 for an unknown file.
        /// </summary>
        public int StatusCode { get; }

        /// <summary>
        /// The response body. Never null; empty for a 404.
        /// </summary>
        public byte[] Content { get; }

        /// <summary>
        /// The <c>Content-Type</c> header value, for example <c>text/javascript; charset=utf-8</c>.
        /// </summary>
        public string ContentType { get; }

        /// <summary>
        /// The <c>Cache-Control</c> header value: <c>no-store</c> for the application page (it carries the relay base
        /// path), a year and <c>immutable</c> for fingerprinted files under <c>assets/</c>, and <c>no-cache</c> for the rest.
        /// </summary>
        public string CacheControl { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="statusCode">HTTP status code.</param>
        /// <param name="content">Body bytes.</param>
        /// <param name="contentType">Content type header value.</param>
        /// <param name="cacheControl">Cache-Control header value.</param>
        /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
        public DashboardAsset(int statusCode, byte[] content, string contentType, string cacheControl)
        {
            StatusCode = statusCode;
            Content = content ?? throw new ArgumentNullException(nameof(content));
            ContentType = contentType ?? throw new ArgumentNullException(nameof(contentType));
            CacheControl = cacheControl ?? throw new ArgumentNullException(nameof(cacheControl));
        }

        #endregion
    }
}
