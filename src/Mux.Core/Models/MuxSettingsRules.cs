namespace Mux.Core.Models
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// Normalization and validation rules for <see cref="MuxSettings"/> values. Every method is pure and stateless.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public static class MuxSettingsRules
    {
        #region Public-Methods

        /// <summary>
        /// Normalizes a compaction strategy string.
        /// </summary>
        /// <param name="value">The raw strategy value.</param>
        /// <param name="normalized">The normalized value when successful.</param>
        /// <returns>True if the input matched a supported strategy; otherwise false.</returns>
        public static bool TryNormalizeCompactionStrategy(string? value, out string normalized)
        {
            string candidate = (value ?? string.Empty).Trim().ToLowerInvariant();

            switch (candidate)
            {
                case "summary":
                    normalized = "summary";
                    return true;
                case "trim":
                    normalized = "trim";
                    return true;
                default:
                    normalized = "summary";
                    return false;
            }
        }

        /// <summary>
        /// Normalizes a skill listing mode string.
        /// </summary>
        /// <param name="value">The raw mode value.</param>
        /// <param name="normalized">The normalized value (<c>relevant</c>, <c>all</c>, or <c>none</c>).</param>
        /// <returns>True if the input matched a supported mode; otherwise false.</returns>
        public static bool TryNormalizeSkillListingMode(string? value, out string normalized)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "relevant":
                    normalized = "relevant";
                    return true;
                case "all":
                    normalized = "all";
                    return true;
                case "none":
                case "off":
                    normalized = "none";
                    return true;
                default:
                    normalized = "relevant";
                    return false;
            }
        }

        /// <summary>
        /// Returns whether a value is a non-blank, valid .NET regular expression.
        /// </summary>
        /// <param name="value">The candidate pattern. May be null.</param>
        /// <returns>True when the value compiles as a regular expression; otherwise false.</returns>
        public static bool IsValidPattern(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            try
            {
                _ = new System.Text.RegularExpressions.Regex(value);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// Returns a new list holding the default project skill roots.
        /// </summary>
        /// <returns>The defaults: <c>.mux/skills</c>, <c>.claude/skills</c>, <c>.agents/skills</c>.</returns>
        public static List<string> DefaultProjectSkillRoots()
        {
            return new List<string> { ".mux/skills", ".claude/skills", ".agents/skills" };
        }

        /// <summary>
        /// Normalizes a list of project skill roots: trims entries, converts backslashes to forward slashes,
        /// drops blank, rooted, and parent-escaping entries and duplicates, and restores the defaults when
        /// nothing usable remains.
        /// </summary>
        /// <param name="roots">The raw roots. May be null.</param>
        /// <returns>The normalized roots; never null or empty.</returns>
        public static List<string> NormalizeProjectSkillRoots(List<string>? roots)
        {
            List<string> result = new List<string>();
            if (roots != null)
            {
                foreach (string raw in roots)
                {
                    string candidate = (raw ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');
                    if (candidate.Length == 0
                        || candidate.StartsWith("/", StringComparison.Ordinal)
                        || System.IO.Path.IsPathRooted(candidate)
                        || candidate.Split('/').Contains(".."))
                    {
                        continue;
                    }

                    if (!result.Contains(candidate))
                    {
                        result.Add(candidate);
                    }
                }
            }

            return result.Count > 0 ? result : DefaultProjectSkillRoots();
        }

        /// <summary>
        /// Normalizes a default enqueue behavior string.
        /// </summary>
        /// <param name="value">The raw behavior value.</param>
        /// <param name="normalized">The normalized value when successful.</param>
        /// <returns>True if the input matched a supported behavior; otherwise false.</returns>
        public static bool TryNormalizeDefaultEnqueueBehavior(string? value, out string normalized)
        {
            string candidate = (value ?? string.Empty).Trim().ToLowerInvariant().Replace("-", "_");

            switch (candidate)
            {
                case "ask":
                    normalized = "ask";
                    return true;
                case "run_now":
                case "runnow":
                case "parallel":
                    normalized = "run_now";
                    return true;
                case "queue_after":
                case "queueafter":
                case "queue":
                    normalized = "queue_after";
                    return true;
                case "add_to_focused":
                case "addtofocused":
                case "focused":
                    normalized = "add_to_focused";
                    return true;
                default:
                    normalized = "ask";
                    return false;
            }
        }

        #endregion
    }
}
