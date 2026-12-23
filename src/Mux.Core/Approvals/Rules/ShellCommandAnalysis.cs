namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    /// A best-effort reading of a shell command line for approval rules: the normalized whole command, its simple
    /// commands (split on <c>;</c>, <c>&amp;&amp;</c>, <c>||</c>, <c>|</c>, <c>&amp;</c>, and newlines outside quotes),
    /// the text inside command substitutions, and whether it substitutes or redirects to a file. This is not a shell
    /// parser and not a sandbox: it exists so that an allow rule such as <c>dotnet test *</c> cannot approve
    /// <c>dotnet test; rm -rf ~</c>, and a deny rule such as <c>rm *</c> still catches <c>make &amp;&amp; rm -rf ~</c>.
    /// <para>Thread safety: immutable after <see cref="Analyze"/> returns.</para>
    /// </summary>
    public sealed class ShellCommandAnalysis
    {
        #region Public-Members

        /// <summary>The whole command with runs of whitespace collapsed to one space and trimmed. Never null.</summary>
        public string Normalized { get; private set; } = string.Empty;

        /// <summary>The simple commands, normalized, in order; empty ones dropped. Never null.</summary>
        public IReadOnlyList<string> Segments => _Segments;

        /// <summary>The normalized text inside <c>$( )</c>, backticks, <c>&lt;( )</c>, and <c>&gt;( )</c>. Never null.</summary>
        public IReadOnlyList<string> Substitutions => _Substitutions;

        /// <summary>True when the command has more than one simple command.</summary>
        public bool IsCompound => _Segments.Count > 1;

        /// <summary>True when the command runs a command substitution or process substitution outside single quotes.</summary>
        public bool HasSubstitution { get; private set; } = false;

        /// <summary>True when the command redirects input or output to or from a file (descriptor duplication such as
        /// <c>2&gt;&amp;1</c> does not count).</summary>
        public bool HasFileRedirection { get; private set; } = false;

        #endregion

        #region Private-Members

        private readonly List<string> _Segments = new List<string>();
        private readonly List<string> _Substitutions = new List<string>();

        #endregion

        #region Constructors-and-Factories

        private ShellCommandAnalysis()
        {
        }

        /// <summary>
        /// Analyze a command line.
        /// </summary>
        /// <param name="command">The command line; null is treated as empty.</param>
        /// <returns>The analysis. Never null.</returns>
        public static ShellCommandAnalysis Analyze(string? command)
        {
            ShellCommandAnalysis result = new ShellCommandAnalysis();
            string text = command ?? string.Empty;
            result.Normalized = Collapse(text);

            StringBuilder current = new StringBuilder();
            bool inSingle = false;
            bool inDouble = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                char next = i + 1 < text.Length ? text[i + 1] : '\0';

                if (c == '\\' && !inSingle && i + 1 < text.Length)
                {
                    current.Append(c).Append(next);
                    i++;
                    continue;
                }

                if (c == '\'' && !inDouble)
                {
                    inSingle = !inSingle;
                    current.Append(c);
                    continue;
                }

                if (c == '"' && !inSingle)
                {
                    inDouble = !inDouble;
                    current.Append(c);
                    continue;
                }

                if (!inSingle && ((c == '$' && next == '(') || ((c == '<' || c == '>') && next == '(') || c == '`'))
                {
                    result.HasSubstitution = true;
                    int end = c == '`' ? text.IndexOf('`', i + 1) : FindClosingParen(text, i + 2);
                    int start = c == '`' ? i + 1 : i + 2;
                    string inner = end < 0 ? text.Substring(start) : text.Substring(start, end - start);
                    AddRange(result._Substitutions, Analyze(inner)._Segments);
                    int stop = end < 0 ? text.Length - 1 : end;
                    current.Append(text, i, stop - i + 1);
                    i = stop;
                    continue;
                }

                if (inSingle || inDouble)
                {
                    current.Append(c);
                    continue;
                }

                if (c == ';' || c == '\n' || c == '\r' || c == '|' || c == '&')
                {
                    bool duplication = c == '&' && i > 0 && (text[i - 1] == '>' || text[i - 1] == '<');
                    if (!duplication)
                    {
                        result.AddSegment(current.ToString());
                        current.Clear();
                        if ((c == '|' && next == '|') || (c == '&' && next == '&')) i++;
                        continue;
                    }
                }

                if ((c == '>' || c == '<') && !IsDescriptorDuplication(text, i))
                {
                    result.HasFileRedirection = true;
                }

                current.Append(c);
            }

            result.AddSegment(current.ToString());
            return result;
        }

        #endregion

        #region Private-Methods

        private void AddSegment(string segment)
        {
            string normalized = Collapse(segment);
            if (normalized.Length > 0) _Segments.Add(normalized);
        }

        private static void AddRange(List<string> target, IReadOnlyList<string> items)
        {
            foreach (string item in items) target.Add(item);
        }

        private static bool IsDescriptorDuplication(string text, int index)
        {
            // ">&1", "2>&1", "<&0", and ">>" followed by "&" are descriptor operations, not files.
            int j = index + 1;
            if (j < text.Length && text[j] == text[index]) j++;
            return j < text.Length && text[j] == '&';
        }

        private static int FindClosingParen(string text, int start)
        {
            int depth = 1;
            bool inSingle = false;
            bool inDouble = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\' && !inSingle) { i++; continue; }
                if (c == '\'' && !inDouble) { inSingle = !inSingle; continue; }
                if (c == '"' && !inSingle) { inDouble = !inDouble; continue; }
                if (inSingle || inDouble) continue;
                if (c == '(') depth++;
                if (c == ')' && --depth == 0) return i;
            }

            return -1;
        }

        private static string Collapse(string text)
        {
            StringBuilder builder = new StringBuilder(text.Length);
            bool pendingSpace = false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }

                if (pendingSpace) builder.Append(' ');
                pendingSpace = false;
                builder.Append(c);
            }

            return builder.ToString();
        }

        #endregion
    }
}
