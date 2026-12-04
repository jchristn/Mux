namespace Mux.Core
{
    /// <summary>
    /// Identifier prefixes and other values shared across mux. Every PrettyId prefix is defined here.
    /// </summary>
    public static class Constants
    {
        #region Public-Members

        /// <summary>Prefix of endpoint identifiers (<see cref="Mux.Core.Models.EndpointConfig.Id"/>).</summary>
        public const string EndpointIdPrefix = "ep_";

        /// <summary>Prefix of MCP server identifiers (<see cref="Mux.Core.Models.McpServerConfig.Id"/>).</summary>
        public const string McpServerIdPrefix = "mcp_";

        /// <summary>Prefix of prompt profile identifiers (<see cref="Mux.Core.Models.PromptProfile.Id"/>).</summary>
        public const string PromptProfileIdPrefix = "prm_";

        /// <summary>Prefix of subagent identifiers (<see cref="Mux.Core.Subagents.SubagentDefinition.Id"/>).</summary>
        public const string SubagentIdPrefix = "sag_";

        /// <summary>Prefix of hook identifiers (<see cref="Mux.Core.Plugins.HookDefinition.Id"/>).</summary>
        public const string HookIdPrefix = "hok_";

        /// <summary>Prefix of custom command identifiers (<see cref="Mux.Core.Plugins.CustomCommandDefinition.Id"/>).</summary>
        public const string CustomCommandIdPrefix = "cmd_";

        /// <summary>Prefix of web search provider identifiers (<see cref="Mux.Core.Models.ExternalSearchProviderConfig.Id"/>).</summary>
        public const string SearchProviderIdPrefix = "srp_";

        /// <summary>Prefix of local server request history entry identifiers (<c>requests.db</c>).</summary>
        public const string RequestHistoryIdPrefix = "rqh_";

        /// <summary>Prefix of local server audit record identifiers (<c>requests.db</c>).</summary>
        public const string AuditRecordIdPrefix = "aud_";

        /// <summary>Prefix of session identifiers minted by the local server (<c>POST /v3.0/api/sessions</c>). Sessions
        /// created by older versions and by other surfaces keep their GUID ids, which stay valid.</summary>
        public const string SessionIdPrefix = "ses_";

        #endregion
    }
}
