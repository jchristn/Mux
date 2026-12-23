namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;

    /// <summary>
    /// OpenAI Codex CLI: <c>config.toml</c> in the Codex home (<c>$CODEX_HOME</c>, default <c>~/.codex</c>), servers as
    /// <c>[mcp_servers.&lt;name&gt;]</c> tables with <c>command</c>, <c>args</c>, <c>env</c>, <c>url</c>,
    /// <c>bearer_token_env_var</c>, <c>http_headers</c>, <c>env_http_headers</c>, and <c>enabled</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public sealed class CodexImportSource : IMcpImportSource
    {
        #region Public-Members

        /// <inheritdoc/>
        public string Id => "codex";

        /// <inheritdoc/>
        public string DisplayName => "Codex";

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public IReadOnlyList<McpImportLocation> GetLocations(McpImportEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            return new List<McpImportLocation>
            {
                new McpImportLocation(Id, Path.Combine(environment.CodexHome, "config.toml"), McpImportScopeEnum.User)
            };
        }

        /// <inheritdoc/>
        public List<McpImportRawServer> Read(string content, McpImportLocation location, McpImportEnvironment environment)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (location == null) throw new ArgumentNullException(nameof(location));
            Dictionary<string, object?> root = McpTomlReader.Parse(content);
            List<McpImportRawServer> servers = new List<McpImportRawServer>();
            if (!root.TryGetValue("mcp_servers", out object? table) || table == null) return servers;
            if (table is not Dictionary<string, object?> map) throw new McpImportFormatException("Invalid configuration: mcp_servers is not a table.");
            foreach (KeyValuePair<string, object?> entry in map)
            {
                servers.Add(ReadServer(entry.Key, entry.Value));
            }

            return servers;
        }

        #endregion

        #region Private-Methods

        private static McpImportRawServer ReadServer(string name, object? value)
        {
            McpImportRawServer raw = new McpImportRawServer { Name = name };
            if (value is not Dictionary<string, object?> server)
            {
                raw.Warnings.Add("The entry is not a table.");
                return raw;
            }

            raw.Command = Text(server, "command");
            raw.Url = Text(server, "url");
            if (!string.IsNullOrWhiteSpace(raw.Url) && string.IsNullOrWhiteSpace(raw.Command)) raw.Type = "http";
            if (server.TryGetValue("args", out object? args))
            {
                if (args is List<object?> list)
                {
                    foreach (object? item in list)
                    {
                        string? text = Scalar(item);
                        if (text != null) raw.Args.Add(text);
                    }
                }
                else if (Scalar(args) is string single)
                {
                    raw.Args.Add(single);
                }
            }

            CopyTable(server, "env", raw.Env);
            CopyTable(server, "http_headers", raw.Headers);
            if (server.TryGetValue("env_http_headers", out object? envHeaders) && envHeaders is Dictionary<string, object?> fromEnv)
            {
                foreach (KeyValuePair<string, object?> header in fromEnv)
                {
                    string? variable = Scalar(header.Value);
                    if (!string.IsNullOrWhiteSpace(variable)) raw.Headers[header.Key] = "${" + variable!.Trim() + "}";
                }
            }

            string? bearerVariable = Text(server, "bearer_token_env_var");
            if (!string.IsNullOrWhiteSpace(bearerVariable)) raw.Headers["Authorization"] = "Bearer ${" + bearerVariable!.Trim() + "}";
            if (server.TryGetValue("enabled", out object? enabled) && enabled is bool on && !on) raw.Enabled = false;
            if (!string.IsNullOrWhiteSpace(Text(server, "cwd"))) raw.Warnings.Add("The working directory (cwd) is not imported; mux starts the server in the session's directory.");
            return raw;
        }

        private static string? Text(Dictionary<string, object?> table, string key)
        {
            return table.TryGetValue(key, out object? value) ? Scalar(value) : null;
        }

        private static string? Scalar(object? value)
        {
            switch (value)
            {
                case string s: return s;
                case bool b: return b ? "true" : "false";
                case long l: return l.ToString(CultureInfo.InvariantCulture);
                case double d: return d.ToString(CultureInfo.InvariantCulture);
                default: return null;
            }
        }

        private static void CopyTable(Dictionary<string, object?> server, string key, Dictionary<string, string> into)
        {
            if (!server.TryGetValue(key, out object? value) || value is not Dictionary<string, object?> table) return;
            foreach (KeyValuePair<string, object?> entry in table)
            {
                string? text = Scalar(entry.Value);
                if (text != null) into[entry.Key] = text;
            }
        }

        #endregion
    }
}
