namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    /// What request history records. Only <c>/v3.0/api/*</c> calls are recorded (not the health probe, the dashboard
    /// page, the OpenAPI document, or WebSocket upgrades). Credential headers and credential query parameters are
    /// redacted. Bodies are never stored for routes that carry secrets (sign-in, Mux Cloud sign-in, tickets and
    /// bootstrap codes, settings writes, unmasked endpoint export, endpoint sync) or conversation content (chat,
    /// sessions, runs), nor for the history and audit routes themselves; for those only lengths are kept.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class RequestCapturePolicy
    {
        #region Public-Members

        /// <summary>
        /// The value stored in place of a redacted header or query parameter.
        /// </summary>
        public const string Redacted = "(redacted)";

        /// <summary>
        /// Path prefixes whose request and response bodies are never stored, for any method.
        /// </summary>
        public static IReadOnlyList<string> ExcludedBodyPrefixes { get; } = new List<string>
        {
            "/v3.0/api/endpoint-sync",
            "/v3.0/api/session",
            "/v3.0/api/cloud/login",
            "/v3.0/api/endpoints/export/unmasked",
            "/v3.0/api/ws-tickets",
            "/v3.0/api/bootstrap-codes",
            "/v3.0/api/chat",
            "/v3.0/api/sessions",
            "/v3.0/api/runs",
            "/v3.0/api/request-history",
            "/v3.0/api/audit"
        };

        #endregion

        #region Private-Members

        private static readonly HashSet<string> _SecretHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Authorization", "Proxy-Authorization", "Cookie", "Set-Cookie"
        };

        private static readonly HashSet<string> _SecretQuery = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ticket", "apiKey", "api_key", "key", "token", "code", "password", "secret"
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether a call to the path is recorded at all.
        /// </summary>
        /// <param name="path">The path without the query string.</param>
        /// <returns>True for <c>/v3.0/api/*</c> other than the health probe.</returns>
        public static bool ShouldCapture(string? path)
        {
            if (String.IsNullOrEmpty(path)) return false;
            if (path.Equals("/v3.0/api/health", StringComparison.OrdinalIgnoreCase)) return false;
            return path.StartsWith("/v3.0/api/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Whether a call's bodies are never stored.
        /// </summary>
        /// <param name="method">The HTTP method.</param>
        /// <param name="path">The path without the query string.</param>
        /// <returns>True when only body lengths are kept.</returns>
        public static bool BodiesExcluded(string? method, string? path)
        {
            if (String.IsNullOrEmpty(path)) return true;
            foreach (string prefix in ExcludedBodyPrefixes)
            {
                if (IsUnder(path, prefix)) return true;
            }

            // A settings write can carry the API key; the read is masked and may be kept.
            if (IsUnder(path, "/v3.0/api/settings") && !String.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// Whether a header carries a credential and is redacted: <c>Authorization</c>, <c>Proxy-Authorization</c>,
        /// <c>Cookie</c>, <c>Set-Cookie</c>, and any name containing <c>api-key</c>, <c>token</c>, or <c>secret</c>.
        /// </summary>
        /// <param name="name">The header name.</param>
        /// <returns>True to redact.</returns>
        public static bool IsSecretHeader(string? name)
        {
            if (String.IsNullOrEmpty(name)) return false;
            return _SecretHeaders.Contains(name)
                || name.Contains("api-key", StringComparison.OrdinalIgnoreCase)
                || name.Contains("apikey", StringComparison.OrdinalIgnoreCase)
                || name.Contains("token", StringComparison.OrdinalIgnoreCase)
                || name.Contains("secret", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Redact the values of credential parameters (<c>ticket</c>, <c>apiKey</c>, <c>token</c>, <c>code</c>, and the
        /// like) in a query string.
        /// </summary>
        /// <param name="query">The query string, with or without the leading <c>?</c>.</param>
        /// <returns>The query without the leading <c>?</c>, credential values replaced; empty when none.</returns>
        public static string RedactQuery(string? query)
        {
            if (String.IsNullOrEmpty(query)) return string.Empty;
            string text = query.StartsWith("?", StringComparison.Ordinal) ? query.Substring(1) : query;
            if (text.Length == 0) return string.Empty;
            StringBuilder builder = new StringBuilder();
            foreach (string pair in text.Split('&'))
            {
                if (builder.Length > 0) builder.Append('&');
                int equals = pair.IndexOf('=');
                string name = equals < 0 ? pair : pair.Substring(0, equals);
                if (equals >= 0 && _SecretQuery.Contains(Uri.UnescapeDataString(name))) builder.Append(name).Append('=').Append(Redacted);
                else builder.Append(pair);
            }

            return builder.ToString();
        }

        #endregion

        #region Private-Methods

        private static bool IsUnder(string path, string prefix)
        {
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            return path.Length == prefix.Length || path[prefix.Length] == '/';
        }

        #endregion
    }
}
