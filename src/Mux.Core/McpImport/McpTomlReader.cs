namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    /// <summary>
    /// Reads the subset of TOML that MCP client configuration files use (Codex <c>config.toml</c>): tables and
    /// arrays of tables with bare, quoted, and dotted keys; basic, literal, and multi-line strings; integers, floats,
    /// booleans, and dates (kept as text); arrays; and inline tables. The result is a tree of
    /// <see cref="Dictionary{TKey, TValue}"/> (tables), <see cref="List{T}"/> (arrays), <see cref="string"/>,
    /// <see cref="long"/>, <see cref="double"/>, and <see cref="bool"/>.
    /// <para>Thread safety: each instance parses one document on one thread; <see cref="Parse"/> is safe to call
    /// concurrently.</para>
    /// </summary>
    public sealed class McpTomlReader
    {
        #region Private-Members

        private readonly string _Text;
        private int _Pos = 0;
        private int _Line = 1;

        #endregion

        #region Constructors-and-Factories

        private McpTomlReader(string text)
        {
            _Text = text;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Parses a TOML document.
        /// </summary>
        /// <param name="text">The document text. Must not be null; may be empty.</param>
        /// <returns>The root table, keyed ordinally. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
        /// <exception cref="McpImportFormatException">Thrown when the text is not valid TOML of the supported subset.</exception>
        public static Dictionary<string, object?> Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            McpTomlReader reader = new McpTomlReader(text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text);
            return reader.ParseDocument();
        }

        #endregion

        #region Private-Methods

        private Dictionary<string, object?> ParseDocument()
        {
            Dictionary<string, object?> root = new Dictionary<string, object?>(StringComparer.Ordinal);
            Dictionary<string, object?> current = root;
            while (true)
            {
                SkipWhitespaceCommentsAndNewlines();
                if (AtEnd) break;
                char c = _Text[_Pos];
                if (c == '[')
                {
                    bool arrayOfTables = Peek(1) == '[';
                    _Pos += arrayOfTables ? 2 : 1;
                    List<string> path = ParseKeyPath();
                    SkipInlineWhitespace();
                    Expect(']');
                    if (arrayOfTables) Expect(']');
                    current = arrayOfTables ? AppendTable(root, path) : OpenTable(root, path);
                    EndOfLine();
                    continue;
                }

                List<string> keys = ParseKeyPath();
                SkipInlineWhitespace();
                Expect('=');
                SkipInlineWhitespace();
                object? value = ParseValue();
                Assign(current, keys, value);
                EndOfLine();
            }

            return root;
        }

        private bool AtEnd => _Pos >= _Text.Length;

        private char Peek(int offset)
        {
            int at = _Pos + offset;
            return at < _Text.Length ? _Text[at] : '\0';
        }

        private McpImportFormatException Error(string message)
        {
            return new McpImportFormatException("Invalid TOML: " + message, _Line);
        }

        private void Expect(char c)
        {
            if (AtEnd || _Text[_Pos] != c) throw Error("expected '" + c + "'");
            _Pos++;
        }

        private void SkipInlineWhitespace()
        {
            while (!AtEnd && (_Text[_Pos] == ' ' || _Text[_Pos] == '\t')) _Pos++;
        }

        private void SkipComment()
        {
            if (!AtEnd && _Text[_Pos] == '#')
            {
                while (!AtEnd && _Text[_Pos] != '\n') _Pos++;
            }
        }

        private void SkipWhitespaceCommentsAndNewlines()
        {
            while (!AtEnd)
            {
                char c = _Text[_Pos];
                if (c == ' ' || c == '\t' || c == '\r') _Pos++;
                else if (c == '\n') { _Pos++; _Line++; }
                else if (c == '#') SkipComment();
                else break;
            }
        }

        private void EndOfLine()
        {
            SkipInlineWhitespace();
            SkipComment();
            if (AtEnd) return;
            if (_Text[_Pos] == '\r') _Pos++;
            if (AtEnd) return;
            if (_Text[_Pos] != '\n') throw Error("unexpected '" + _Text[_Pos] + "' after a value");
            _Pos++;
            _Line++;
        }

        private List<string> ParseKeyPath()
        {
            List<string> keys = new List<string>();
            while (true)
            {
                SkipInlineWhitespace();
                keys.Add(ParseKey());
                SkipInlineWhitespace();
                if (!AtEnd && _Text[_Pos] == '.')
                {
                    _Pos++;
                    continue;
                }

                return keys;
            }
        }

        private string ParseKey()
        {
            if (AtEnd) throw Error("expected a key");
            char c = _Text[_Pos];
            if (c == '"') return ParseBasicString();
            if (c == '\'') return ParseLiteralString();
            int start = _Pos;
            while (!AtEnd && IsBareKeyChar(_Text[_Pos])) _Pos++;
            if (_Pos == start) throw Error("expected a key");
            return _Text.Substring(start, _Pos - start);
        }

        private static bool IsBareKeyChar(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
        }

        private object? ParseValue()
        {
            if (AtEnd) throw Error("expected a value");
            char c = _Text[_Pos];
            if (c == '"')
            {
                if (Peek(1) == '"' && Peek(2) == '"') return ParseMultilineBasicString();
                return ParseBasicString();
            }

            if (c == '\'')
            {
                if (Peek(1) == '\'' && Peek(2) == '\'') return ParseMultilineLiteralString();
                return ParseLiteralString();
            }

            if (c == '[') return ParseArray();
            if (c == '{') return ParseInlineTable();
            return ParseScalar();
        }

        private string ParseBasicString()
        {
            Expect('"');
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                if (AtEnd || _Text[_Pos] == '\n') throw Error("unterminated string");
                char c = _Text[_Pos++];
                if (c == '"') return sb.ToString();
                if (c == '\\') AppendEscape(sb);
                else sb.Append(c);
            }
        }

        private string ParseMultilineBasicString()
        {
            _Pos += 3;
            if (!AtEnd && _Text[_Pos] == '\r') _Pos++;
            if (!AtEnd && _Text[_Pos] == '\n') { _Pos++; _Line++; }
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                if (AtEnd) throw Error("unterminated multi-line string");
                if (_Text[_Pos] == '"' && Peek(1) == '"' && Peek(2) == '"')
                {
                    _Pos += 3;
                    return sb.ToString();
                }

                char c = _Text[_Pos++];
                if (c == '\n') _Line++;
                if (c == '\\')
                {
                    // A backslash at the end of a line trims the newline and the whitespace that follows it.
                    if (!AtEnd && (_Text[_Pos] == '\n' || _Text[_Pos] == '\r' || _Text[_Pos] == ' ' || _Text[_Pos] == '\t'))
                    {
                        while (!AtEnd && char.IsWhiteSpace(_Text[_Pos]))
                        {
                            if (_Text[_Pos] == '\n') _Line++;
                            _Pos++;
                        }

                        continue;
                    }

                    AppendEscape(sb);
                }
                else
                {
                    sb.Append(c);
                }
            }
        }

        private void AppendEscape(StringBuilder sb)
        {
            if (AtEnd) throw Error("unterminated escape");
            char e = _Text[_Pos++];
            switch (e)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u': sb.Append(ParseUnicode(4)); break;
                case 'U': sb.Append(ParseUnicode(8)); break;
                default: throw Error("unknown escape '\\" + e + "'");
            }
        }

        private string ParseUnicode(int digits)
        {
            if (_Pos + digits > _Text.Length) throw Error("short unicode escape");
            string hex = _Text.Substring(_Pos, digits);
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code) || code < 0 || code > 0x10FFFF)
            {
                throw Error("invalid unicode escape");
            }

            _Pos += digits;
            return char.ConvertFromUtf32(code);
        }

        private string ParseLiteralString()
        {
            Expect('\'');
            int start = _Pos;
            while (!AtEnd && _Text[_Pos] != '\'' && _Text[_Pos] != '\n') _Pos++;
            if (AtEnd || _Text[_Pos] != '\'') throw Error("unterminated literal string");
            string value = _Text.Substring(start, _Pos - start);
            _Pos++;
            return value;
        }

        private string ParseMultilineLiteralString()
        {
            _Pos += 3;
            if (!AtEnd && _Text[_Pos] == '\r') _Pos++;
            if (!AtEnd && _Text[_Pos] == '\n') { _Pos++; _Line++; }
            int end = _Text.IndexOf("'''", _Pos, StringComparison.Ordinal);
            if (end < 0) throw Error("unterminated multi-line literal string");
            string value = _Text.Substring(_Pos, end - _Pos);
            foreach (char c in value)
            {
                if (c == '\n') _Line++;
            }

            _Pos = end + 3;
            return value;
        }

        private List<object?> ParseArray()
        {
            Expect('[');
            List<object?> items = new List<object?>();
            while (true)
            {
                SkipWhitespaceCommentsAndNewlines();
                if (AtEnd) throw Error("unterminated array");
                if (_Text[_Pos] == ']')
                {
                    _Pos++;
                    return items;
                }

                items.Add(ParseValue());
                SkipWhitespaceCommentsAndNewlines();
                if (AtEnd) throw Error("unterminated array");
                if (_Text[_Pos] == ',')
                {
                    _Pos++;
                    continue;
                }

                if (_Text[_Pos] != ']') throw Error("expected ',' or ']' in an array");
            }
        }

        private Dictionary<string, object?> ParseInlineTable()
        {
            Expect('{');
            Dictionary<string, object?> table = new Dictionary<string, object?>(StringComparer.Ordinal);
            SkipInlineWhitespace();
            if (!AtEnd && _Text[_Pos] == '}')
            {
                _Pos++;
                return table;
            }

            while (true)
            {
                List<string> keys = ParseKeyPath();
                SkipInlineWhitespace();
                Expect('=');
                SkipInlineWhitespace();
                Assign(table, keys, ParseValue());
                SkipInlineWhitespace();
                if (AtEnd) throw Error("unterminated inline table");
                if (_Text[_Pos] == ',')
                {
                    _Pos++;
                    SkipInlineWhitespace();
                    continue;
                }

                Expect('}');
                return table;
            }
        }

        private object ParseScalar()
        {
            int start = _Pos;
            while (!AtEnd)
            {
                char c = _Text[_Pos];
                if (c == ',' || c == ']' || c == '}' || c == '#' || c == '\n' || c == '\r') break;
                if ((c == ' ' || c == '\t') && !LooksLikeDateTimeSpace(start)) break;
                _Pos++;
            }

            string raw = _Text.Substring(start, _Pos - start).Trim();
            if (raw.Length == 0) throw Error("expected a value");
            if (raw == "true") return true;
            if (raw == "false") return false;
            string digits = raw.Replace("_", string.Empty);
            if (long.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long integer)) return integer;
            if (digits.StartsWith("0x", StringComparison.Ordinal) && long.TryParse(digits.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hex)) return hex;
            if (digits == "inf" || digits == "+inf") return double.PositiveInfinity;
            if (digits == "-inf") return double.NegativeInfinity;
            if (digits == "nan" || digits == "+nan" || digits == "-nan") return double.NaN;
            if (double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return number;
            if (raw.Length >= 8 && char.IsDigit(raw[0]) && raw.IndexOf('-') > 0) return raw;
            throw Error("unrecognized value '" + raw + "'");
        }

        // A date-time may separate its date and time with a space ("1979-05-27 07:32:00"); keep reading in that case.
        private bool LooksLikeDateTimeSpace(int start)
        {
            int length = _Pos - start;
            if (length != 10) return false;
            string head = _Text.Substring(start, length);
            return head.Length == 10 && head[4] == '-' && head[7] == '-' && _Pos + 1 < _Text.Length && char.IsDigit(_Text[_Pos + 1]);
        }

        private Dictionary<string, object?> OpenTable(Dictionary<string, object?> root, List<string> path)
        {
            Dictionary<string, object?> table = root;
            foreach (string key in path)
            {
                table = Descend(table, key);
            }

            return table;
        }

        private Dictionary<string, object?> AppendTable(Dictionary<string, object?> root, List<string> path)
        {
            Dictionary<string, object?> parent = root;
            for (int i = 0; i < path.Count - 1; i++)
            {
                parent = Descend(parent, path[i]);
            }

            string last = path[path.Count - 1];
            if (!parent.TryGetValue(last, out object? existing) || existing == null)
            {
                existing = new List<object?>();
                parent[last] = existing;
            }

            if (existing is not List<object?> list) throw Error("'" + last + "' is not an array of tables");
            Dictionary<string, object?> table = new Dictionary<string, object?>(StringComparer.Ordinal);
            list.Add(table);
            return table;
        }

        private Dictionary<string, object?> Descend(Dictionary<string, object?> table, string key)
        {
            if (!table.TryGetValue(key, out object? existing) || existing == null)
            {
                Dictionary<string, object?> created = new Dictionary<string, object?>(StringComparer.Ordinal);
                table[key] = created;
                return created;
            }

            if (existing is Dictionary<string, object?> child) return child;
            if (existing is List<object?> list && list.Count > 0 && list[list.Count - 1] is Dictionary<string, object?> lastTable) return lastTable;
            throw Error("'" + key + "' is already a value, not a table");
        }

        private void Assign(Dictionary<string, object?> table, List<string> keys, object? value)
        {
            Dictionary<string, object?> target = table;
            for (int i = 0; i < keys.Count - 1; i++)
            {
                target = Descend(target, keys[i]);
            }

            string last = keys[keys.Count - 1];
            if (target.ContainsKey(last)) throw Error("duplicate key '" + last + "'");
            target[last] = value;
        }

        #endregion
    }
}
