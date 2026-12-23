namespace Mux.Core.Enums
{
    /// <summary>
    /// What an approval subject's canonical string describes, which decides how a rule pattern matches it.
    /// </summary>
    public enum ApprovalSubjectKindEnum
    {
        /// <summary>A shell command line (<c>run_process</c>, <c>process_start</c>). Compound commands match per segment.</summary>
        Command = 0,

        /// <summary>A file or directory path, relative to the working directory when inside it, with forward slashes.</summary>
        Path = 1,

        /// <summary>A lower-case host name (<c>web_retrieve</c>).</summary>
        Host = 2,

        /// <summary>A search or glob pattern, a query, or a subagent name.</summary>
        Text = 3,

        /// <summary>The compact JSON arguments of any other tool, including MCP tools.</summary>
        Arguments = 4
    }
}
