namespace Test.Shared.Suites
{
    /// <summary>
    /// What an approval rules REST test read from one chat stream.
    /// </summary>
    internal sealed class ApprovalRulesStreamResult
    {
        /// <summary>
        /// How many approval requests the stream carried.
        /// </summary>
        public int Approvals { get; set; }

        /// <summary>
        /// The assistant text the stream carried. Never null.
        /// </summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// The suggested pattern on the approval request, or null.
        /// </summary>
        public string? SuggestedPattern { get; set; }

        /// <summary>
        /// The decision the server recorded, or null.
        /// </summary>
        public string? RecordedDecision { get; set; }

        /// <summary>
        /// The rule that matched the tool call, or null.
        /// </summary>
        public string? MatchedRule { get; set; }
    }
}
