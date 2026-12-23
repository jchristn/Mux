namespace Mux.Core.McpImport
{
    using System;

    /// <summary>
    /// Builds and reads the stable keys import uses: source keys (<c>cursor:user</c>) and candidate ids
    /// (<c>cursor:user:github</c>).
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class McpImportKeys
    {
        #region Public-Methods

        /// <summary>
        /// The key of a source's files of one scope.
        /// </summary>
        /// <param name="sourceId">The source id. Must not be null.</param>
        /// <param name="scope">The scope.</param>
        /// <returns>For example <c>cursor:user</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="sourceId"/> is null.</exception>
        public static string SourceKey(string sourceId, McpImportScopeEnum scope)
        {
            if (sourceId == null) throw new ArgumentNullException(nameof(sourceId));
            return sourceId + ":" + ScopeName(scope);
        }

        /// <summary>
        /// The id of one candidate server.
        /// </summary>
        /// <param name="sourceId">The source id. Must not be null.</param>
        /// <param name="scope">The scope.</param>
        /// <param name="name">The server name. Must not be null.</param>
        /// <returns>For example <c>cursor:user:github</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static string CandidateId(string sourceId, McpImportScopeEnum scope, string name)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            return SourceKey(sourceId, scope) + ":" + name;
        }

        /// <summary>
        /// The lower-case name of a scope as it appears in keys and on the wire.
        /// </summary>
        /// <param name="scope">The scope.</param>
        /// <returns><c>user</c> or <c>project</c>.</returns>
        public static string ScopeName(McpImportScopeEnum scope)
        {
            return scope == McpImportScopeEnum.Project ? "project" : "user";
        }

        /// <summary>
        /// Whether a selector names a source key: an exact key (<c>cursor:user</c>), or a bare source id
        /// (<c>cursor</c>), which matches only the user scope so project files always need naming.
        /// </summary>
        /// <param name="selector">The selector, compared case-insensitively. Null matches nothing.</param>
        /// <param name="sourceId">The source id.</param>
        /// <param name="scope">The scope.</param>
        /// <returns>True when the selector names the source key.</returns>
        public static bool Matches(string? selector, string sourceId, McpImportScopeEnum scope)
        {
            if (string.IsNullOrWhiteSpace(selector)) return false;
            string trimmed = selector!.Trim();
            if (string.Equals(trimmed, SourceKey(sourceId, scope), StringComparison.OrdinalIgnoreCase)) return true;
            return scope == McpImportScopeEnum.User && string.Equals(trimmed, sourceId, StringComparison.OrdinalIgnoreCase);
        }

        #endregion
    }
}
