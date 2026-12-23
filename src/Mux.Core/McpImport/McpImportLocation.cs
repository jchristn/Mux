namespace Mux.Core.McpImport
{
    using System;

    /// <summary>
    /// One configuration file an MCP client may keep, whether or not it exists.
    /// <para>Thread safety: immutable after construction.</para>
    /// </summary>
    public sealed class McpImportLocation
    {
        #region Public-Members

        /// <summary>
        /// The id of the source that owns the file (for example <c>cursor</c>). Never null or blank.
        /// </summary>
        public string SourceId { get; }

        /// <summary>
        /// The absolute path of the file. Never null or blank.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// Whether the file is the user's own or a project's.
        /// </summary>
        public McpImportScopeEnum Scope { get; }

        /// <summary>
        /// The key that groups this file with the source's other files of the same scope, for example
        /// <c>cursor:user</c> or <c>claude-code:project</c>. Never null.
        /// </summary>
        public string SourceKey => McpImportKeys.SourceKey(SourceId, Scope);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportLocation"/> class.
        /// </summary>
        /// <param name="sourceId">The owning source's id. Must not be null or blank.</param>
        /// <param name="path">The absolute file path. Must not be null or blank.</param>
        /// <param name="scope">The file's scope.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="sourceId"/> or <paramref name="path"/> is blank.</exception>
        public McpImportLocation(string sourceId, string path, McpImportScopeEnum scope)
        {
            if (string.IsNullOrWhiteSpace(sourceId)) throw new ArgumentException("The source id is required.", nameof(sourceId));
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("The path is required.", nameof(path));
            SourceId = sourceId;
            Path = path;
            Scope = scope;
        }

        #endregion
    }
}
