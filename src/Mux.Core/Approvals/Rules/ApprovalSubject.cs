namespace Mux.Core.Approvals.Rules
{
    using System;
    using Mux.Core.Enums;

    /// <summary>
    /// What an approval rule's pattern is matched against for one tool call: the tool name, the canonical subject
    /// string, its kind, and (for commands) the shell analysis. Built by <see cref="ApprovalSubjectBuilder"/>.
    /// <para>Thread safety: immutable.</para>
    /// </summary>
    public sealed class ApprovalSubject
    {
        #region Public-Members

        /// <summary>The tool name as the model called it. Never null.</summary>
        public string ToolName { get; }

        /// <summary>The canonical subject string a rule pattern matches. Never null; may be empty.</summary>
        public string Canonical { get; }

        /// <summary>What <see cref="Canonical"/> describes.</summary>
        public ApprovalSubjectKindEnum Kind { get; }

        /// <summary>The shell analysis when <see cref="Kind"/> is <see cref="ApprovalSubjectKindEnum.Command"/>; otherwise null.</summary>
        public ShellCommandAnalysis? Command { get; }

        /// <summary>Whether patterns compare case-insensitively for this subject (hosts always; paths on Windows).</summary>
        public bool IgnoreCase { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalSubject"/> class.
        /// </summary>
        /// <param name="toolName">The tool name; null becomes empty.</param>
        /// <param name="canonical">The canonical subject; null becomes empty.</param>
        /// <param name="kind">What the subject describes.</param>
        /// <param name="ignoreCase">Whether patterns compare case-insensitively.</param>
        public ApprovalSubject(string? toolName, string? canonical, ApprovalSubjectKindEnum kind, bool ignoreCase)
        {
            ToolName = toolName ?? string.Empty;
            Canonical = canonical ?? string.Empty;
            Kind = kind;
            IgnoreCase = ignoreCase;
            Command = kind == ApprovalSubjectKindEnum.Command ? ShellCommandAnalysis.Analyze(Canonical) : null;
            if (Command != null) Canonical = Command.Normalized;
        }

        #endregion
    }
}
