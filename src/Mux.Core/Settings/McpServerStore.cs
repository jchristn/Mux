namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Models;

    /// <summary>
    /// Reads and writes the MCP server configurations (<c>mcp-servers.json</c>, shape <c>{ "servers": [ ... ] }</c>)
    /// under <c>mcp-servers.lock</c>. Every server gets an <c>mcp_</c> id. Change servers through
    /// <see cref="McpServerMutations"/>.
    /// <para>Thread safety: see <see cref="ConfigRecordStore{TDocument, TRecord}"/>.</para>
    /// </summary>
    public sealed class McpServerStore : ConfigRecordStore<McpServersFile, McpServerConfig>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "mcp-servers.json";

        /// <inheritdoc/>
        public override string IdPrefix => Constants.McpServerIdPrefix;

        /// <inheritdoc/>
        public override string RecordKind => "MCP server";

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the MCP server change";

        /// <inheritdoc/>
        protected override IReadOnlyList<string> RecordsPath => _RecordsPath;

        #endregion

        #region Private-Members

        private static readonly string[] _RecordsPath = new string[] { "servers" };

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

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override List<McpServerConfig>? GetRecords(McpServersFile document)
        {
            return document.Servers;
        }

        /// <inheritdoc/>
        protected override void SetRecords(McpServersFile document, List<McpServerConfig> records)
        {
            document.Servers = records;
        }

        #endregion
    }
}
