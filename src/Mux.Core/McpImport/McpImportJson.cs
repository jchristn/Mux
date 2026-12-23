namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.Json;

    /// <summary>
    /// Reads the JSON and JSONC (comments and trailing commas, as VS Code writes) server maps most MCP clients use:
    /// an object whose properties are server names and whose values hold <c>command</c>, <c>args</c>, <c>env</c>,
    /// <c>type</c>, <c>url</c>, and <c>headers</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class McpImportJson
    {
        #region Private-Members

        private static readonly JsonDocumentOptions _Options = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            MaxDepth = 64
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Parses a JSON or JSONC document. A blank document parses as an empty object.
        /// </summary>
        /// <param name="content">The text. Must not be null.</param>
        /// <returns>The parsed document; the caller disposes it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is null.</exception>
        /// <exception cref="McpImportFormatException">Thrown when the text is not JSON or its root is not an object.</exception>
        public static JsonDocument Parse(string content)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            string text = content.Length > 0 && content[0] == '\uFEFF' ? content.Substring(1) : content;
            if (string.IsNullOrWhiteSpace(text)) text = "{}";
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(text, _Options);
            }
            catch (JsonException ex)
            {
                int line = ex.LineNumber.HasValue ? (int)ex.LineNumber.Value + 1 : 0;
                throw new McpImportFormatException("Invalid JSON: " + FirstSentence(ex.Message), line);
            }

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new McpImportFormatException("Invalid configuration: the top level is not a JSON object.");
            }

            return document;
        }

        /// <summary>
        /// Follows a path of property names from an element.
        /// </summary>
        /// <param name="element">The starting element.</param>
        /// <param name="path">The property names, compared exactly.</param>
        /// <param name="found">The element at the end of the path when every step is an object property.</param>
        /// <returns>True when the path exists.</returns>
        public static bool TryGetPath(JsonElement element, IEnumerable<string> path, out JsonElement found)
        {
            found = element;
            if (path == null) return true;
            foreach (string name in path)
            {
                if (found.ValueKind != JsonValueKind.Object || !found.TryGetProperty(name, out JsonElement next))
                {
                    return false;
                }

                found = next;
            }

            return true;
        }

        /// <summary>
        /// Reads a server map (an object of name to server definition).
        /// </summary>
        /// <param name="map">The map. Anything but an object yields an error.</param>
        /// <param name="urlMeansSse">True when a bare <c>url</c> means the legacy SSE transport (Gemini CLI); false
        /// when it means streamable HTTP.</param>
        /// <returns>The servers in document order. Never null.</returns>
        /// <exception cref="McpImportFormatException">Thrown when <paramref name="map"/> is not an object.</exception>
        public static List<McpImportRawServer> ReadServerMap(JsonElement map, bool urlMeansSse)
        {
            if (map.ValueKind == JsonValueKind.Null || map.ValueKind == JsonValueKind.Undefined) return new List<McpImportRawServer>();
            if (map.ValueKind != JsonValueKind.Object) throw new McpImportFormatException("Invalid configuration: the server list is not a JSON object.");
            List<McpImportRawServer> servers = new List<McpImportRawServer>();
            foreach (JsonProperty property in map.EnumerateObject())
            {
                servers.Add(ReadServer(property.Name, property.Value, urlMeansSse));
            }

            return servers;
        }

        /// <summary>
        /// The text of a scalar JSON value: strings as-is, numbers and booleans in invariant form; null otherwise.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The text, or null for objects, arrays, and null.</returns>
        public static string? ScalarText(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.String: return value.GetString();
                case JsonValueKind.Number: return value.GetRawText();
                case JsonValueKind.True: return "true";
                case JsonValueKind.False: return "false";
                default: return null;
            }
        }

        #endregion

        #region Private-Methods

        private static McpImportRawServer ReadServer(string name, JsonElement value, bool urlMeansSse)
        {
            McpImportRawServer raw = new McpImportRawServer { Name = name };
            if (value.ValueKind != JsonValueKind.Object)
            {
                raw.Warnings.Add("The entry is not a JSON object.");
                return raw;
            }

            string? type = OptionalString(value, "type") ?? OptionalString(value, "transport");
            raw.Type = string.IsNullOrWhiteSpace(type) ? null : type!.Trim().ToLowerInvariant();
            raw.Command = OptionalString(value, "command");
            if (value.TryGetProperty("args", out JsonElement args))
            {
                if (args.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement arg in args.EnumerateArray())
                    {
                        string? text = ScalarText(arg);
                        if (text != null) raw.Args.Add(text);
                    }
                }
                else if (ScalarText(args) is string single)
                {
                    raw.Args.Add(single);
                }
            }

            ReadStringMap(value, "env", raw.Env);
            ReadStringMap(value, "headers", raw.Headers);

            string? httpUrl = OptionalString(value, "httpUrl");
            string? url = OptionalString(value, "url") ?? OptionalString(value, "serverUrl");
            if (!string.IsNullOrWhiteSpace(httpUrl))
            {
                raw.Url = httpUrl;
                if (raw.Type == null) raw.Type = "http";
            }
            else if (!string.IsNullOrWhiteSpace(url))
            {
                raw.Url = url;
                if (raw.Type == null && urlMeansSse && string.IsNullOrWhiteSpace(raw.Command)) raw.Type = "sse";
            }

            if (value.TryGetProperty("disabled", out JsonElement disabled) && disabled.ValueKind == JsonValueKind.True) raw.Enabled = false;
            if (value.TryGetProperty("enabled", out JsonElement enabled) && enabled.ValueKind == JsonValueKind.False) raw.Enabled = false;
            if (!string.IsNullOrWhiteSpace(OptionalString(value, "cwd"))) raw.Warnings.Add("The working directory (cwd) is not imported; mux starts the server in the session's directory.");
            if (!string.IsNullOrWhiteSpace(OptionalString(value, "envFile"))) raw.Warnings.Add("The envFile setting is not imported; copy its variables into the server's environment.");
            return raw;
        }

        private static string? OptionalString(JsonElement value, string name)
        {
            return value.TryGetProperty(name, out JsonElement property) ? ScalarText(property) : null;
        }

        private static void ReadStringMap(JsonElement value, string name, Dictionary<string, string> into)
        {
            if (!value.TryGetProperty(name, out JsonElement map) || map.ValueKind != JsonValueKind.Object) return;
            foreach (JsonProperty entry in map.EnumerateObject())
            {
                string? text = ScalarText(entry.Value);
                if (text != null && !string.IsNullOrWhiteSpace(entry.Name)) into[entry.Name] = text;
            }
        }

        private static string FirstSentence(string message)
        {
            int at = message.IndexOf(". ", StringComparison.Ordinal);
            string first = at > 0 ? message.Substring(0, at + 1) : message;
            return first.ToString(CultureInfo.InvariantCulture);
        }

        #endregion
    }
}
