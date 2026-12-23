namespace Mux.Core.Approvals
{
    using System;

    /// <summary>
    /// Maps the answer strings every approval surface returns to an <see cref="ApprovalDecision"/>:
    /// <list type="bullet">
    /// <item><c>y</c>, <c>yes</c>, empty, or anything unrecognized: approve once (the long-standing behavior of the
    /// terminal prompt, kept for compatibility).</item>
    /// <item><c>n</c> or <c>no</c>: deny.</item>
    /// <item><c>always</c>: approve everything for the rest of the run (<see cref="ApprovalDecision.AlwaysThisSession"/>).</item>
    /// <item><c>always-tool</c>: approve and save an allow rule for the tool.</item>
    /// <item><c>always-pattern</c> or <c>always-pattern:&lt;glob&gt;</c>: approve and save an allow rule for the tool and the
    /// glob (the suggested pattern when none is given).</item>
    /// </list>
    /// Matching is case-insensitive and ignores surrounding whitespace (but not the glob's own case).
    /// <para>Thread safety: stateless and safe to call concurrently.</para>
    /// </summary>
    public static class ApprovalResponseParser
    {
        #region Public-Members

        /// <summary>The answer that approves once.</summary>
        public const string Approve = "y";

        /// <summary>The answer that denies.</summary>
        public const string Deny = "n";

        /// <summary>The answer that approves for the rest of the run.</summary>
        public const string AlwaysSession = "always";

        /// <summary>The answer that saves an allow rule for the tool.</summary>
        public const string AlwaysTool = "always-tool";

        /// <summary>The answer prefix that saves an allow rule for a pattern; append <c>:&lt;glob&gt;</c> to choose it.</summary>
        public const string AlwaysPattern = "always-pattern";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether an answer string is one of the recognized forms (used by servers to validate client verdicts).
        /// </summary>
        /// <param name="response">The answer.</param>
        /// <returns>True when recognized.</returns>
        public static bool IsRecognized(string? response)
        {
            string trimmed = (response ?? string.Empty).Trim();
            return trimmed.Length == 0
                || Is(trimmed, "y") || Is(trimmed, "yes") || Is(trimmed, "n") || Is(trimmed, "no")
                || Is(trimmed, AlwaysSession) || Is(trimmed, AlwaysTool) || Is(trimmed, AlwaysPattern)
                || trimmed.StartsWith(AlwaysPattern + ":", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Normalize a verdict a remote client sent (REST or WebSocket) to its canonical form: <c>y</c>, <c>n</c>,
        /// <c>always</c>, <c>always-tool</c>, <c>always-pattern</c>, or <c>always-pattern:&lt;glob&gt;</c> with the glob's case
        /// kept. Anything else, including null and empty, becomes <c>n</c>, because a server must never approve a
        /// verdict it does not understand.
        /// </summary>
        /// <param name="verdict">The client's verdict.</param>
        /// <returns>The canonical verdict.</returns>
        public static string NormalizeRemote(string? verdict)
        {
            string trimmed = (verdict ?? string.Empty).Trim();
            if (trimmed.StartsWith(AlwaysPattern + ":", StringComparison.OrdinalIgnoreCase))
            {
                string pattern = trimmed.Substring(AlwaysPattern.Length + 1).Trim();
                return pattern.Length == 0 ? AlwaysPattern : AlwaysPattern + ":" + pattern;
            }

            string lower = trimmed.ToLowerInvariant();
            if (lower == Approve) return Approve;
            if (lower == AlwaysSession || lower == AlwaysTool || lower == AlwaysPattern) return lower;
            return Deny;
        }

        /// <summary>
        /// Build the answer that saves a pattern rule.
        /// </summary>
        /// <param name="pattern">The glob; null or blank asks for the suggested pattern.</param>
        /// <returns>The answer string.</returns>
        public static string ForPattern(string? pattern)
        {
            return string.IsNullOrWhiteSpace(pattern) ? AlwaysPattern : AlwaysPattern + ":" + pattern.Trim();
        }

        /// <summary>
        /// Parse an answer and record a chosen pattern on the request.
        /// </summary>
        /// <param name="response">The answer; null is treated as empty (approve once).</param>
        /// <param name="request">The request the answer is for; receives <see cref="ApprovalRequest.ChosenPattern"/>.</param>
        /// <returns>The decision.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
        public static ApprovalDecision Apply(string? response, ApprovalRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            string trimmed = (response ?? string.Empty).Trim();
            if (trimmed.StartsWith(AlwaysPattern + ":", StringComparison.OrdinalIgnoreCase))
            {
                string pattern = trimmed.Substring(AlwaysPattern.Length + 1).Trim();
                request.ChosenPattern = pattern.Length == 0 ? null : pattern;
                return ApprovalDecision.AlwaysPatternSaved;
            }

            return Parse(trimmed);
        }

        /// <summary>
        /// Parse an answer without a request (a pattern in <c>always-pattern:&lt;glob&gt;</c> is ignored).
        /// </summary>
        /// <param name="response">The answer; null is treated as empty (approve once).</param>
        /// <returns>The decision.</returns>
        public static ApprovalDecision Parse(string? response)
        {
            string trimmed = (response ?? string.Empty).Trim();
            if (Is(trimmed, "n") || Is(trimmed, "no")) return ApprovalDecision.Denied;
            if (Is(trimmed, AlwaysSession)) return ApprovalDecision.AlwaysThisSession;
            if (Is(trimmed, AlwaysTool)) return ApprovalDecision.AlwaysToolSaved;
            if (Is(trimmed, AlwaysPattern) || trimmed.StartsWith(AlwaysPattern + ":", StringComparison.OrdinalIgnoreCase)) return ApprovalDecision.AlwaysPatternSaved;
            return ApprovalDecision.Approved;
        }

        #endregion

        #region Private-Methods

        private static bool Is(string value, string expected)
        {
            return string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        }

        #endregion
    }
}
