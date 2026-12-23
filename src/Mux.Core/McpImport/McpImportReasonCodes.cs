namespace Mux.Core.McpImport
{
    /// <summary>
    /// The stable codes for why a candidate is skipped. Surfaces localize them under <c>mcpImport.reason.&lt;code&gt;</c>.
    /// </summary>
    public static class McpImportReasonCodes
    {
        /// <summary>mux already has a server with this name.</summary>
        public const string DuplicateName = "duplicate-name";

        /// <summary>mux already has a server with the same command and arguments, or the same URL.</summary>
        public const string DuplicateDefinition = "duplicate-definition";

        /// <summary>An earlier source in the same scan offers a server with this name or definition.</summary>
        public const string DuplicateInScan = "duplicate-in-scan";

        /// <summary>The server uses the legacy SSE transport.</summary>
        public const string SseUnsupported = "sse-unsupported";

        /// <summary>The server declares a transport mux does not know.</summary>
        public const string UnknownTransport = "unknown-transport";

        /// <summary>The server is turned off in its source.</summary>
        public const string Disabled = "disabled";

        /// <summary>The server has neither a command nor a URL, or no name.</summary>
        public const string Incomplete = "incomplete";

        /// <summary>The server's URL is not an absolute http or https URL.</summary>
        public const string BadUrl = "bad-url";
    }
}
