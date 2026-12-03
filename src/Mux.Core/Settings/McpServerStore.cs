namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;

    /// <summary>
    /// Reads and writes the MCP server configurations (<c>mcp-servers.json</c>, shape <c>{ "servers": [ ... ] }</c>).
    /// <para>Thread safety: see <see cref="ConfigStore"/>.</para>
    /// </summary>
    public sealed class McpServerStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "mcp-servers.json";

        /// <summary>The full path of the file.</summary>
        public string FilePath => PathOf(FileName);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public McpServerStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Parses MCP server configurations from a JSON document in the <c>mcp-servers.json</c> shape. Used for servers
        /// supplied inline or by path on the command line (for example <c>--mcp-config</c>).
        /// </summary>
        /// <param name="json">The JSON document text.</param>
        /// <returns>The parsed servers, or an empty list when the document declares none.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
        /// <exception cref="JsonException">The document is not valid JSON.</exception>
        public static List<McpServerConfig> Parse(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            return ConfigJson.Deserialize<McpServersFile>(json)?.Servers ?? new List<McpServerConfig>();
        }

        /// <summary>
        /// Load the MCP server configurations.
        /// </summary>
        /// <returns>The servers; empty when the file does not exist.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        public List<McpServerConfig> Load()
        {
            if (!File.Exists(FilePath)) return new List<McpServerConfig>();
            return ParseFile(AtomicFile.ReadAllTextShared(FilePath));
        }

        /// <summary>
        /// Load the MCP server configurations.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The servers; empty when the file does not exist.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<McpServerConfig>> LoadAsync(CancellationToken token)
        {
            if (!File.Exists(FilePath)) return new List<McpServerConfig>();
            return ParseFile(await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false));
        }

        /// <summary>
        /// Save the MCP server configurations.
        /// </summary>
        /// <param name="servers">The servers to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="servers"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(List<McpServerConfig> servers)
        {
            if (servers == null) throw new ArgumentNullException(nameof(servers));
            EnsureSeeded();
            ConfigJson.WriteFile(FilePath, new McpServersFile { Servers = servers });
        }

        /// <summary>
        /// Save the MCP server configurations.
        /// </summary>
        /// <param name="servers">The servers to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="servers"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(List<McpServerConfig> servers, CancellationToken token)
        {
            if (servers == null) throw new ArgumentNullException(nameof(servers));
            EnsureSeeded();
            return ConfigJson.WriteFileAsync(FilePath, new McpServersFile { Servers = servers }, token);
        }

        #endregion

        #region Private-Methods

        private List<McpServerConfig> ParseFile(string json)
        {
            try
            {
                return Parse(json);
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(FilePath, ex);
            }
        }

        #endregion
    }
}
