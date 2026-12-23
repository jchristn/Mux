namespace Mux.Core.Approvals.Rules
{
    using System;
    using Mux.Core.Enums;

    /// <summary>
    /// Suggests the pattern an approval prompt offers for "always allow this pattern": for a command its program and
    /// subcommand (<c>dotnet test *</c>, <c>ls *</c>, or <c>git status|git status *</c> for a call with nothing more), for a path its directory (<c>src/Mux.Core/*</c>), for a host or
    /// text the value itself. Tools whose subject is raw JSON (MCP tools and others) get no suggestion.
    /// <para>Thread safety: stateless and safe to call concurrently.</para>
    /// </summary>
    public static class ApprovalPatternSuggester
    {
        #region Public-Methods

        /// <summary>
        /// Suggest a pattern for a tool call.
        /// </summary>
        /// <param name="toolName">The tool name.</param>
        /// <param name="argumentsJson">The call's JSON arguments.</param>
        /// <param name="workingDirectory">The run's working directory.</param>
        /// <returns>The suggested pattern, or null when the tool has no useful pattern.</returns>
        public static string? Suggest(string? toolName, string? argumentsJson, string? workingDirectory)
        {
            return Suggest(ApprovalSubjectBuilder.Build(toolName, argumentsJson, workingDirectory));
        }

        /// <summary>
        /// Suggest a pattern for a subject.
        /// </summary>
        /// <param name="subject">The subject.</param>
        /// <returns>The suggested pattern, or null when the subject has no useful pattern.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="subject"/> is null.</exception>
        public static string? Suggest(ApprovalSubject subject)
        {
            if (subject == null) throw new ArgumentNullException(nameof(subject));
            switch (subject.Kind)
            {
                case ApprovalSubjectKindEnum.Command:
                    return SuggestCommand(subject.Command);
                case ApprovalSubjectKindEnum.Path:
                    return SuggestPath(subject.Canonical);
                case ApprovalSubjectKindEnum.Host:
                case ApprovalSubjectKindEnum.Text:
                    return Escape(subject.Canonical);
                default:
                    return null;
            }
        }

        #endregion

        #region Private-Methods

        private static string? SuggestCommand(ShellCommandAnalysis? command)
        {
            if (command == null || command.Segments.Count == 0) return null;
            string[] tokens = command.Segments[0].Split(' ');
            string program = tokens[0];
            if (program.Length == 0 || program.IndexOfAny(new[] { '|', '*', '?' }) >= 0) return null;
            bool subcommand = tokens.Length > 1 && LooksLikeSubcommand(tokens[1]);
            string prefix = subcommand ? program + " " + tokens[1] : program;
            if (prefix.IndexOfAny(new[] { '|', '*', '?' }) >= 0) return null;

            // A call with nothing after the prefix must match its own suggestion, so offer the bare form too.
            int used = subcommand ? 2 : 1;
            return tokens.Length > used ? prefix + " *" : prefix + "|" + prefix + " *";
        }

        private static bool LooksLikeSubcommand(string token)
        {
            if (token.Length == 0 || token.Length > 40) return false;
            foreach (char c in token)
            {
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ':')) return false;
            }

            return char.IsLetter(token[0]);
        }

        private static string? SuggestPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int slash = path.LastIndexOf('/');
            if (slash <= 0) return Escape(path);
            return Escape(path.Substring(0, slash)) + "/*";
        }

        private static string? Escape(string value)
        {
            // The glob dialect cannot escape *, ?, or |, so a value containing them gets no suggestion.
            if (string.IsNullOrEmpty(value) || value.IndexOfAny(new[] { '|', '*', '?' }) >= 0) return null;
            return value;
        }

        #endregion
    }
}
