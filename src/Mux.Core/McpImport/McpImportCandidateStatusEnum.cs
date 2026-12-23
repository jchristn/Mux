namespace Mux.Core.McpImport
{
    /// <summary>
    /// Whether a server found in another tool's configuration can be imported.
    /// </summary>
    public enum McpImportCandidateStatusEnum
    {
        /// <summary>
        /// New to mux and importable.
        /// </summary>
        New,

        /// <summary>
        /// mux already has a server with the same name, the same command and arguments, or the same URL, or an earlier
        /// source in the same scan offers it. Skipped.
        /// </summary>
        Duplicate,

        /// <summary>
        /// Uses something mux cannot run, such as the legacy SSE transport. Skipped.
        /// </summary>
        Unsupported,

        /// <summary>
        /// Turned off in the tool it came from. Skipped.
        /// </summary>
        Disabled,

        /// <summary>
        /// Missing what it needs to run (no command and no URL, or a malformed URL). Skipped.
        /// </summary>
        Invalid
    }
}
