namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Replaces the user's approval rules (<c>PUT /v3.0/api/settings/approval-rules</c>).
    /// </summary>
    public sealed class ApprovalRulesRequest
    {
        /// <summary>The new rules, in order. Required; an empty list removes every rule.</summary>
        public List<ApprovalRuleDto>? Rules { get; set; }
    }
}
