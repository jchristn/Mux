namespace Mux.Server.Security
{
    using System;

    /// <summary>
    /// Builds and reads the dashboard session cookie. The cookie is <c>HttpOnly</c> (script cannot read it),
    /// <c>SameSite=Strict</c> (other sites cannot send it), path <c>/</c>, a browser-session cookie, and <c>Secure</c>
    /// when the server uses TLS. Its name carries the port, so two local servers on different ports keep separate
    /// sessions.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class SessionCookie
    {
        #region Public-Methods

        /// <summary>
        /// The cookie name for a server port: <c>mux_session_PORT</c>.
        /// </summary>
        /// <param name="port">The server port.</param>
        /// <returns>The cookie name.</returns>
        public static string Name(int port)
        {
            return "mux_session_" + port;
        }

        /// <summary>
        /// The <c>Set-Cookie</c> value that stores a session token.
        /// </summary>
        /// <param name="port">The server port.</param>
        /// <param name="token">The session token.</param>
        /// <param name="ssl">Whether to add <c>Secure</c>.</param>
        /// <returns>The header value.</returns>
        public static string Build(int port, string token, bool ssl)
        {
            return Name(port) + "=" + token + "; Path=/; HttpOnly; SameSite=Strict" + (ssl ? "; Secure" : string.Empty);
        }

        /// <summary>
        /// The <c>Set-Cookie</c> value that deletes the session cookie.
        /// </summary>
        /// <param name="port">The server port.</param>
        /// <param name="ssl">Whether to add <c>Secure</c>.</param>
        /// <returns>The header value.</returns>
        public static string Clear(int port, bool ssl)
        {
            return Name(port) + "=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0" + (ssl ? "; Secure" : string.Empty);
        }

        /// <summary>
        /// Read the session token from a <c>Cookie</c> request header.
        /// </summary>
        /// <param name="cookieHeader">The header value; null returns null.</param>
        /// <param name="port">The server port.</param>
        /// <returns>The token, or null when absent.</returns>
        public static string? Read(string? cookieHeader, int port)
        {
            if (String.IsNullOrWhiteSpace(cookieHeader)) return null;
            string name = Name(port);
            foreach (string part in cookieHeader.Split(';'))
            {
                string pair = part.Trim();
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                if (!String.Equals(pair.Substring(0, eq).Trim(), name, StringComparison.Ordinal)) continue;
                string value = pair.Substring(eq + 1).Trim();
                return value.Length == 0 ? null : value;
            }

            return null;
        }

        #endregion
    }
}
