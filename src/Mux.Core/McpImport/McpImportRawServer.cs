namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One server as another tool describes it, before it is mapped onto a mux <see cref="Mux.Core.Models.McpServerConfig"/>.
    /// Values are copied verbatim, including any variable references.
    /// </summary>
    public sealed class McpImportRawServer
    {
        #region Private-Members

        private string _Name = string.Empty;
        private List<string> _Args = new List<string>();
        private Dictionary<string, string> _Env = new Dictionary<string, string>(StringComparer.Ordinal);
        private Dictionary<string, string> _Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private List<string> _Warnings = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>
        /// The server's name in the source. Never null; may be empty when the source omitted it.
        /// </summary>
        public string Name
        {
            get => _Name;
            set => _Name = value ?? string.Empty;
        }

        /// <summary>
        /// The declared transport, lower case (<c>stdio</c>, <c>http</c>, <c>streamable-http</c>, <c>sse</c>), or null
        /// when the source infers it from the fields present.
        /// </summary>
        public string? Type { get; set; }

        /// <summary>
        /// The command to start a stdio server, or null.
        /// </summary>
        public string? Command { get; set; }

        /// <summary>
        /// The command's arguments. Never null.
        /// </summary>
        public List<string> Args
        {
            get => _Args;
            set => _Args = value ?? new List<string>();
        }

        /// <summary>
        /// Environment variables for a stdio server. Never null.
        /// </summary>
        public Dictionary<string, string> Env
        {
            get => _Env;
            set => _Env = value ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        /// <summary>
        /// The URL of a remote server, or null.
        /// </summary>
        public string? Url { get; set; }

        /// <summary>
        /// HTTP headers for a remote server, keyed case-insensitively. Never null.
        /// </summary>
        public Dictionary<string, string> Headers
        {
            get => _Headers;
            set => _Headers = value ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// False when the source has the server turned off. Defaults to true.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Notes the source reader made while reading the server (for example a field mux has no place for). Never null.
        /// </summary>
        public List<string> Warnings
        {
            get => _Warnings;
            set => _Warnings = value ?? new List<string>();
        }

        #endregion
    }
}
