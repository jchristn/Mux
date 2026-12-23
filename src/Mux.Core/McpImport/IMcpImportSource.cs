namespace Mux.Core.McpImport
{
    using System.Collections.Generic;

    /// <summary>
    /// An MCP client whose configuration mux can import from. Each implementation knows its files on every platform
    /// and how to read them. Register a new client in <see cref="McpImportSourceRegistry"/>.
    /// <para>Thread safety: implementations are stateless and safe to call concurrently.</para>
    /// </summary>
    public interface IMcpImportSource
    {
        /// <summary>
        /// The stable id, lower-case kebab (for example <c>claude-desktop</c>).
        /// </summary>
        string Id { get; }

        /// <summary>
        /// The product name shown to the user (for example <c>Claude Desktop</c>).
        /// </summary>
        string DisplayName { get; }

        /// <summary>
        /// The files this client may keep in the given environment, user files first. A file that does not exist is still
        /// listed; the scan skips it.
        /// </summary>
        /// <param name="environment">The directories to look in. Must not be null.</param>
        /// <returns>The candidate files. Never null.</returns>
        IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment);

        /// <summary>
        /// Reads the servers in one of this client's files.
        /// </summary>
        /// <param name="content">The file's text. Must not be null.</param>
        /// <param name="location">The file. Must not be null.</param>
        /// <param name="environment">The scan's directories (used for project-relative entries). Must not be null.</param>
        /// <returns>The servers, in file order. Never null; empty when the file has none.</returns>
        /// <exception cref="McpImportFormatException">Thrown when the file does not parse or has the wrong shape.</exception>
        List<McpImportRawServer> Read(string content, McpImportLocation location, McpImportEnvironment environment);
    }
}
