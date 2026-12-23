namespace Mux.Core.McpImport
{
    using System;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// Text every surface shows for an import candidate: a one-line description of the server, and the reason it is
    /// skipped in the surface's language.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class McpImportText
    {
        #region Public-Members

        /// <summary>
        /// The catalog key prefix of the localized skip reasons; the reason code follows it.
        /// </summary>
        public const string ReasonKeyPrefix = "mcpImport.reason.";

        #endregion

        #region Public-Methods

        /// <summary>
        /// A one-line description of a server: its command and arguments, or its URL.
        /// </summary>
        /// <param name="server">The server. Must not be null.</param>
        /// <returns>The description. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="server"/> is null.</exception>
        public static string Detail(McpServerConfig server)
        {
            if (server == null) throw new ArgumentNullException(nameof(server));
            if (server.Transport == McpTransportTypeEnum.Http) return server.Url.TrimEnd('/') + server.McpPath;
            return (server.Command + " " + string.Join(" ", server.Args)).Trim();
        }

        /// <summary>
        /// The reason a candidate is skipped, localized by <paramref name="translate"/>, which returns the key itself when it
        /// has no translation (then the English reason is used).
        /// </summary>
        /// <param name="candidate">The candidate. Must not be null.</param>
        /// <param name="translate">Looks up a catalog key. Must not be null.</param>
        /// <returns>The reason, or empty for a new candidate. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static string Reason(McpImportCandidate candidate, Func<string, string> translate)
        {
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            if (translate == null) throw new ArgumentNullException(nameof(translate));
            if (string.IsNullOrEmpty(candidate.ReasonCode)) return candidate.Reason ?? string.Empty;
            string key = ReasonKeyPrefix + candidate.ReasonCode;
            string localized = translate(key);
            return string.IsNullOrEmpty(localized) || string.Equals(localized, key, StringComparison.Ordinal) ? candidate.Reason ?? candidate.ReasonCode! : localized;
        }

        #endregion
    }
}
