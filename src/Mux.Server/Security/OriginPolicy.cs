namespace Mux.Server.Security
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Decides which browser origins may call the API. Same-origin callers (the dashboard served by this server) are
    /// always acceptable; cross-origin callers only when listed in <c>rest.allowedOrigins</c>. CORS headers are sent only
    /// for listed origins, so CORS is closed by default. Requests without an <c>Origin</c> header (native clients, the
    /// VS Code extension, the Mux Cloud forwarder, top-level navigation) are not affected.
    /// <para>Thread safety: immutable after construction; safe to call concurrently.</para>
    /// </summary>
    public sealed class OriginPolicy
    {
        #region Private-Members

        private readonly HashSet<string> _Allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string _Scheme;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="allowedOrigins">Cross-origin browser origins allowed; null means none. <c>*</c> is ignored.</param>
        /// <param name="ssl">Whether the server uses TLS (decides the scheme of its own origin).</param>
        public OriginPolicy(IEnumerable<string>? allowedOrigins, bool ssl)
        {
            _Scheme = ssl ? "https" : "http";
            if (allowedOrigins == null) return;
            foreach (string origin in allowedOrigins)
            {
                if (String.IsNullOrWhiteSpace(origin)) continue;
                string trimmed = origin.Trim().TrimEnd('/');
                if (trimmed.Length > 0 && trimmed != "*") _Allowed.Add(trimmed);
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether the origin is listed for cross-origin access (and so receives CORS headers).
        /// </summary>
        /// <param name="origin">The <c>Origin</c> header value. Null or blank returns false.</param>
        /// <returns>True when listed.</returns>
        public bool IsListed(string? origin)
        {
            if (String.IsNullOrWhiteSpace(origin)) return false;
            return _Allowed.Contains(origin.Trim().TrimEnd('/'));
        }

        /// <summary>
        /// Whether the origin is this server's own origin as addressed by the request's <c>Host</c> header.
        /// </summary>
        /// <param name="origin">The <c>Origin</c> header value.</param>
        /// <param name="host">The request's <c>Host</c> header value.</param>
        /// <returns>True when same-origin.</returns>
        public bool IsSameOrigin(string? origin, string? host)
        {
            if (String.IsNullOrWhiteSpace(origin) || String.IsNullOrWhiteSpace(host)) return false;
            return String.Equals(origin.Trim().TrimEnd('/'), _Scheme + "://" + host.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Whether a request carrying this origin may use a browser credential (the session cookie) or exchange one:
        /// no <c>Origin</c> header, the server's own origin, or a listed origin.
        /// </summary>
        /// <param name="origin">The <c>Origin</c> header value; null or blank is acceptable.</param>
        /// <param name="host">The request's <c>Host</c> header value.</param>
        /// <returns>True when acceptable.</returns>
        public bool IsAcceptable(string? origin, string? host)
        {
            if (String.IsNullOrWhiteSpace(origin)) return true;
            return IsSameOrigin(origin, host) || IsListed(origin);
        }

        #endregion
    }
}
