namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// The MCP clients mux imports from, in the order a scan visits them (which decides which source wins when two offer
    /// the same server). Add a client by implementing <see cref="IMcpImportSource"/> and listing it in
    /// <see cref="CreateDefault"/>.
    /// <para>Thread safety: immutable after construction.</para>
    /// </summary>
    public sealed class McpImportSourceRegistry
    {
        #region Private-Members

        private readonly List<IMcpImportSource> _Sources;

        #endregion

        #region Public-Members

        /// <summary>
        /// The registered sources in scan order. Never null.
        /// </summary>
        public IReadOnlyList<IMcpImportSource> Sources => _Sources;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportSourceRegistry"/> class.
        /// </summary>
        /// <param name="sources">The sources in scan order. Must not be null; null entries are dropped.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when two sources share an id.</exception>
        public McpImportSourceRegistry(IEnumerable<IMcpImportSource> sources)
        {
            if (sources == null) throw new ArgumentNullException(nameof(sources));
            _Sources = sources.Where(s => s != null).ToList();
            string? duplicate = _Sources.GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).FirstOrDefault();
            if (duplicate != null) throw new ArgumentException("Two import sources have the id '" + duplicate + "'.", nameof(sources));
        }

        /// <summary>
        /// The built-in sources: Claude Code, Claude Desktop, Cursor, VS Code, Codex, and Gemini CLI.
        /// </summary>
        /// <returns>A new registry. Never null.</returns>
        public static McpImportSourceRegistry CreateDefault()
        {
            return new McpImportSourceRegistry(new IMcpImportSource[]
            {
                new ClaudeCodeImportSource(),
                new ClaudeDesktopImportSource(),
                new CursorImportSource(),
                new VsCodeImportSource(),
                new CodexImportSource(),
                new GeminiImportSource()
            });
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Finds a source by id, case-insensitively.
        /// </summary>
        /// <param name="id">The id. Null finds nothing.</param>
        /// <returns>The source, or null.</returns>
        public IMcpImportSource? Find(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            return _Sources.FirstOrDefault(s => string.Equals(s.Id, id!.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        #endregion
    }
}
