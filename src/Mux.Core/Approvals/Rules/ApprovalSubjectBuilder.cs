namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.Json;
    using Mux.Core.Enums;

    /// <summary>
    /// Builds the canonical subject an approval rule pattern matches for a tool call:
    /// <list type="bullet">
    /// <item><c>run_process</c>, <c>process_start</c>: the command line (<c>command</c> plus <c>args</c>), whitespace collapsed.</item>
    /// <item><c>read_file</c>, <c>write_file</c>, <c>edit_file</c>, <c>multi_edit</c>, <c>delete_file</c> (<c>file_path</c>) and
    /// <c>list_directory</c>, <c>file_metadata</c>, <c>manage_directory</c> (<c>path</c>): the path relative to the working
    /// directory with forward slashes, or the absolute path (forward slashes) when it is outside.</item>
    /// <item><c>web_retrieve</c>: the lower-case host of <c>url</c>.</item>
    /// <item><c>glob</c>, <c>grep</c>: the <c>pattern</c>; <c>web_search</c>: the <c>query</c>; <c>spawn_subagent</c>: the <c>subagent</c>.</item>
    /// <item>Every other tool, MCP tools included: the arguments as compact JSON.</item>
    /// </list>
    /// <para>Thread safety: stateless and safe to call concurrently.</para>
    /// </summary>
    public static class ApprovalSubjectBuilder
    {
        #region Private-Members

        private static readonly HashSet<string> _CommandTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "run_process", "process_start" };
        private static readonly HashSet<string> _FilePathTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "read_file", "write_file", "edit_file", "multi_edit", "delete_file" };
        private static readonly HashSet<string> _PathTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "list_directory", "file_metadata", "manage_directory" };
        private static readonly Dictionary<string, string> _TextTools = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["glob"] = "pattern",
            ["grep"] = "pattern",
            ["web_search"] = "query",
            ["spawn_subagent"] = "subagent"
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Build the subject for a tool call.
        /// </summary>
        /// <param name="toolName">The tool name; null is treated as empty.</param>
        /// <param name="argumentsJson">The call's JSON arguments; null, blank, or invalid JSON is tolerated.</param>
        /// <param name="workingDirectory">The run's working directory, for relative paths; null or blank uses the process's.</param>
        /// <returns>The subject. Never null.</returns>
        public static ApprovalSubject Build(string? toolName, string? argumentsJson, string? workingDirectory)
        {
            string name = toolName ?? string.Empty;
            JsonElement? args = Parse(argumentsJson);

            if (_CommandTools.Contains(name))
            {
                return new ApprovalSubject(name, CommandLine(args), ApprovalSubjectKindEnum.Command, OperatingSystem.IsWindows());
            }

            if (_FilePathTools.Contains(name) || _PathTools.Contains(name))
            {
                string raw = StringProperty(args, _FilePathTools.Contains(name) ? "file_path" : "path");
                return new ApprovalSubject(name, NormalizePath(raw, workingDirectory), ApprovalSubjectKindEnum.Path, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS());
            }

            if (string.Equals(name, "web_retrieve", StringComparison.OrdinalIgnoreCase))
            {
                return new ApprovalSubject(name, Host(StringProperty(args, "url")), ApprovalSubjectKindEnum.Host, true);
            }

            if (_TextTools.TryGetValue(name, out string? property))
            {
                return new ApprovalSubject(name, StringProperty(args, property), ApprovalSubjectKindEnum.Text, false);
            }

            string compact = args.HasValue ? JsonSerializer.Serialize(args.Value) : (argumentsJson ?? string.Empty).Trim();
            return new ApprovalSubject(name, compact, ApprovalSubjectKindEnum.Arguments, false);
        }

        /// <summary>
        /// The JSON arguments a call of <paramref name="toolName"/> would carry for a subject typed by a person, so
        /// editors can test a rule: <c>{"command": text}</c> for command tools, <c>{"file_path": text}</c> or
        /// <c>{"path": text}</c> for file tools, <c>{"url": text}</c> for <c>web_retrieve</c>, the tool's text property,
        /// and otherwise the text itself when it is a JSON object, or <c>{"value": text}</c>.
        /// </summary>
        /// <param name="toolName">The tool name.</param>
        /// <param name="text">The subject text; null is treated as empty.</param>
        /// <returns>The JSON arguments. Never null.</returns>
        public static string ArgumentsFor(string? toolName, string? text)
        {
            string name = toolName ?? string.Empty;
            string value = text ?? string.Empty;
            string? property = null;
            if (_CommandTools.Contains(name)) property = "command";
            else if (_FilePathTools.Contains(name)) property = "file_path";
            else if (_PathTools.Contains(name)) property = "path";
            else if (string.Equals(name, "web_retrieve", StringComparison.OrdinalIgnoreCase)) property = "url";
            else if (_TextTools.TryGetValue(name, out string? textProperty)) property = textProperty;

            if (property == null)
            {
                JsonElement? parsed = Parse(value);
                if (parsed.HasValue && parsed.Value.ValueKind == JsonValueKind.Object) return JsonSerializer.Serialize(parsed.Value);
                property = "value";
            }

            Dictionary<string, string> args = new Dictionary<string, string> { [property] = value };
            return JsonSerializer.Serialize(args);
        }

        /// <summary>
        /// Normalize a path the way subjects do: resolved against the working directory, relative with forward slashes
        /// when inside it (<c>.</c> for the directory itself), otherwise absolute with forward slashes.
        /// </summary>
        /// <param name="path">The path; null or blank yields empty.</param>
        /// <param name="workingDirectory">The working directory; null or blank uses the process's.</param>
        /// <returns>The normalized path. Never null.</returns>
        public static string NormalizePath(string? path, string? workingDirectory)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            string root = string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory;
            try
            {
                string rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
                string full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(rootFull, path));
                StringComparison comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (string.Equals(Path.TrimEndingDirectorySeparator(full), rootFull, comparison)) return ".";
                string prefix = rootFull + Path.DirectorySeparatorChar;
                if (full.StartsWith(prefix, comparison)) return full.Substring(prefix.Length).Replace('\\', '/');
                return full.Replace('\\', '/');
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException || ex is System.Security.SecurityException)
            {
                return path.Trim().Replace('\\', '/');
            }
        }

        #endregion

        #region Private-Methods

        private static JsonElement? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                using (JsonDocument document = JsonDocument.Parse(json))
                {
                    return document.RootElement.Clone();
                }
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string StringProperty(JsonElement? args, string name)
        {
            if (!args.HasValue || args.Value.ValueKind != JsonValueKind.Object) return string.Empty;
            if (!args.Value.TryGetProperty(name, out JsonElement value)) return string.Empty;
            return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString();
        }

        private static string CommandLine(JsonElement? args)
        {
            StringBuilder builder = new StringBuilder(StringProperty(args, "command"));
            if (args.HasValue && args.Value.ValueKind == JsonValueKind.Object
                && args.Value.TryGetProperty("args", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in list.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) builder.Append(' ').Append(item.GetString());
                }
            }

            return builder.ToString();
        }

        private static string Host(string url)
        {
            string trimmed = url.Trim();
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) && !string.IsNullOrEmpty(uri.Host)) return uri.Host.ToLowerInvariant();
            if (Uri.TryCreate("https://" + trimmed, UriKind.Absolute, out Uri? bare) && !string.IsNullOrEmpty(bare.Host)) return bare.Host.ToLowerInvariant();
            return trimmed.ToLowerInvariant();
        }

        #endregion
    }
}
