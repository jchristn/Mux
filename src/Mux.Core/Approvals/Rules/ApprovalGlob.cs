namespace Mux.Core.Approvals.Rules
{
    using System;

    /// <summary>
    /// The glob dialect of approval rules: <c>*</c> matches any run of characters (spaces and slashes included),
    /// <c>?</c> matches exactly one character, <c>|</c> separates alternatives, and every other character matches
    /// itself. The whole text must match. Matching is linear in practice (no backtracking blow-up).
    /// <para>Thread safety: stateless and safe to call concurrently.</para>
    /// </summary>
    public static class ApprovalGlob
    {
        #region Public-Members

        /// <summary>The longest pattern a rule may carry, in characters.</summary>
        public const int MaxPatternLength = 2048;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether <paramref name="text"/> matches <paramref name="pattern"/> or any of its <c>|</c> alternatives.
        /// A null or blank pattern matches everything; empty alternatives are ignored.
        /// </summary>
        /// <param name="text">The text to test; null is treated as empty.</param>
        /// <param name="pattern">The glob, possibly with <c>|</c> alternatives.</param>
        /// <param name="ignoreCase">Compare characters case-insensitively (invariant culture).</param>
        /// <returns>True when the text matches.</returns>
        public static bool IsMatch(string? text, string? pattern, bool ignoreCase)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return true;
            string value = text ?? string.Empty;
            bool sawAlternative = false;
            foreach (string alternative in pattern.Split('|'))
            {
                string trimmed = alternative.Trim();
                if (trimmed.Length == 0) continue;
                sawAlternative = true;
                if (MatchOne(value, trimmed, ignoreCase)) return true;
            }

            return !sawAlternative;
        }

        /// <summary>
        /// Whether a pattern is acceptable in a rule: at most <see cref="MaxPatternLength"/> characters, no control
        /// characters, and at least one non-empty alternative. Null and blank are acceptable (they match everything).
        /// </summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="reason">Why the pattern is not acceptable; empty when it is.</param>
        /// <returns>True when acceptable.</returns>
        public static bool IsValid(string? pattern, out string reason)
        {
            reason = string.Empty;
            if (string.IsNullOrWhiteSpace(pattern)) return true;
            if (pattern.Length > MaxPatternLength)
            {
                reason = "is longer than " + MaxPatternLength + " characters";
                return false;
            }

            foreach (char c in pattern)
            {
                if (char.IsControl(c))
                {
                    reason = "contains a control character";
                    return false;
                }
            }

            foreach (string alternative in pattern.Split('|'))
            {
                if (alternative.Trim().Length > 0) return true;
            }

            reason = "has no alternative between the | separators";
            return false;
        }

        /// <summary>
        /// Whether a pattern contains a wildcard (<c>*</c> or <c>?</c>).
        /// </summary>
        /// <param name="pattern">The pattern; null has none.</param>
        /// <returns>True when it has a wildcard.</returns>
        public static bool HasWildcard(string? pattern)
        {
            return pattern != null && pattern.IndexOfAny(new[] { '*', '?' }) >= 0;
        }

        #endregion

        #region Private-Methods

        private static bool MatchOne(string text, string pattern, bool ignoreCase)
        {
            int t = 0;
            int p = 0;
            int starPattern = -1;
            int starText = 0;
            while (t < text.Length)
            {
                if (p < pattern.Length && (pattern[p] == '?' || Same(pattern[p], text[t], ignoreCase)))
                {
                    t++;
                    p++;
                }
                else if (p < pattern.Length && pattern[p] == '*')
                {
                    starPattern = p;
                    starText = t;
                    p++;
                }
                else if (starPattern >= 0)
                {
                    p = starPattern + 1;
                    starText++;
                    t = starText;
                }
                else
                {
                    return false;
                }
            }

            while (p < pattern.Length && pattern[p] == '*') p++;
            return p == pattern.Length;
        }

        private static bool Same(char a, char b, bool ignoreCase)
        {
            if (a == b) return true;
            return ignoreCase && char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
        }

        #endregion
    }
}
