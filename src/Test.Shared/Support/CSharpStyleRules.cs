namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;

    /// <summary>
    /// The C# style rules from CODE_STYLE.md that a compiler does not enforce, counted per file: <c>var</c>,
    /// tuples, partial types, and more than one type in a file (nested types count). Comments and string literals
    /// are ignored. The counts are heuristic, line based, and stable; thread safe (no shared mutable state).
    /// </summary>
    public static class CSharpStyleRules
    {
        #region Public-Members

        /// <summary>
        /// Rule name: lines that declare a local with <c>var</c>.
        /// </summary>
        public const string Var = "var";

        /// <summary>
        /// Rule name: lines that use a tuple type, a tuple return, or tuple deconstruction.
        /// </summary>
        public const string Tuple = "tuple";

        /// <summary>
        /// Rule name: lines that declare a partial type.
        /// </summary>
        public const string Partial = "partial";

        /// <summary>
        /// Rule name: the number of type declarations in a file that declares more than one.
        /// </summary>
        public const string Types = "types";

        /// <summary>
        /// Every rule name, in report order.
        /// </summary>
        public static readonly IReadOnlyList<string> All = new List<string> { Var, Tuple, Partial, Types };

        #endregion

        #region Private-Members

        private static readonly Regex _StringLiteral = new Regex("@\"(?:\"\"|[^\"])*\"|\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])'", RegexOptions.Compiled);
        private static readonly Regex _VarDeclaration = new Regex(@"(^|[\s(])var\s+[A-Za-z_@(]", RegexOptions.Compiled);
        private static readonly Regex _TupleType = new Regex(@"\bValueTuple\b|\bTuple\s*<|\bTuple\.Create\b|\w<\(|,\s*\([\w<>?\[\].]+(?:\s+\w+)?\s*,[^)]*\)\s*>|\(\(\s*[\w.\x22]+\s*,(?![^)]*\)\s*=>)", RegexOptions.Compiled);
        private static readonly Regex _TupleReturn = new Regex(@"^\s*(?:(?:public|private|internal|protected|static|async|override|virtual|sealed|new)\s+)*\((?:[\w<>?\[\].]+(?:\s+\w+)?\s*,\s*)+[\w<>?\[\].]+(?:\s+\w+)?\)\??\s+\w+\s*[(<]", RegexOptions.Compiled);
        private static readonly Regex _TupleDeconstruction = new Regex(@"^\s*(?:var\s*)?\((?:\s*(?:[\w<>?\[\].]+\s+)?\w+\s*,)+\s*(?:[\w<>?\[\].]+\s+)?\w+\s*\)\s*=(?!=|>)", RegexOptions.Compiled);
        private static readonly Regex _TupleForeach = new Regex(@"\bforeach\s*\(\s*(?:var\s*)?\(", RegexOptions.Compiled);
        private static readonly Regex _PartialType = new Regex(@"\bpartial\s+(?:class|struct|record|interface)\b", RegexOptions.Compiled);
        private static readonly Regex _TypeDeclaration = new Regex(@"^\s*(?:(?:public|internal|private|protected|sealed|static|abstract|readonly|file|unsafe|new|ref)\s+)*(?:class|struct|enum|interface|record)\s+[A-Z]\w*", RegexOptions.Compiled);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Count the rule violations in one C# source text.
        /// </summary>
        /// <param name="text">The file contents. Null counts as empty.</param>
        /// <returns>Rule name to count, holding only rules with a count above zero; <see cref="Types"/> appears only
        /// when the file declares more than one type.</returns>
        public static Dictionary<string, int> Count(string? text)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (String.IsNullOrEmpty(text)) return counts;

            int types = 0;
            bool inBlockComment = false;
            foreach (string raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                string line = CodeOnly(raw, ref inBlockComment);
                if (line.Trim().Length == 0) continue;
                if (_VarDeclaration.IsMatch(line)) Add(counts, Var);
                if (_TupleType.IsMatch(line) || _TupleReturn.IsMatch(line) || _TupleDeconstruction.IsMatch(line) || _TupleForeach.IsMatch(line)) Add(counts, Tuple);
                if (_PartialType.IsMatch(line)) Add(counts, Partial);
                if (_TypeDeclaration.IsMatch(line)) types++;
            }

            if (types > 1) counts[Types] = types;
            return counts;
        }

        #endregion

        #region Private-Methods

        private static string CodeOnly(string line, ref bool inBlockComment)
        {
            string rest = line;
            if (inBlockComment)
            {
                int close = rest.IndexOf("*/", StringComparison.Ordinal);
                if (close < 0) return string.Empty;
                rest = rest.Substring(close + 2);
                inBlockComment = false;
            }

            rest = _StringLiteral.Replace(rest, "\"\"");
            int lineComment = rest.IndexOf("//", StringComparison.Ordinal);
            if (lineComment >= 0) rest = rest.Substring(0, lineComment);
            int open = rest.IndexOf("/*", StringComparison.Ordinal);
            while (open >= 0)
            {
                int close = rest.IndexOf("*/", open + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    inBlockComment = true;
                    return rest.Substring(0, open);
                }

                rest = rest.Substring(0, open) + rest.Substring(close + 2);
                open = rest.IndexOf("/*", StringComparison.Ordinal);
            }

            return rest;
        }

        private static void Add(Dictionary<string, int> counts, string rule)
        {
            counts[rule] = counts.TryGetValue(rule, out int value) ? value + 1 : 1;
        }

        #endregion
    }
}
