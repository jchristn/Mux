namespace Mux.Server.Models
{
    /// <summary>
    /// Response of <c>GET /v3.0/api/auth/context</c>: who the caller is and what the remote policy allows, so a
    /// dashboard can gate its UI without reimplementing the policy (AUTH-13). The server enforces the same rules.
    /// </summary>
    public class AuthContextDto
    {
        /// <summary>The principal: <c>localKey</c> or <c>cloudRelay</c>.</summary>
        public string Principal { get; set; } = string.Empty;

        /// <summary>The scheme: <c>bearer</c>, <c>session</c>, or <c>ticket</c>.</summary>
        public string Scheme { get; set; } = string.Empty;

        /// <summary>Whether the request came through the Mux Cloud relay.</summary>
        public bool Relayed { get; set; }

        /// <summary>The relay base path, for example <c>/m/mch_abc</c>, or null for a direct call.</summary>
        public string? RelayBasePath { get; set; }

        /// <summary>Whether this caller may answer tool approvals (always true for direct callers; for relayed callers,
        /// <c>cloud.allowRemoteToolApproval</c>).</summary>
        public bool ToolApprovalAllowed { get; set; }

        /// <summary>The request id.</summary>
        public string RequestId { get; set; } = string.Empty;
    }
}
