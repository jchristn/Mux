namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.RegularExpressions;
    using Mux.Core.Models;

    /// <summary>
    /// Expands, validates, and normalizes environment variable references in configuration values: <c>${VAR}</c>,
    /// <c>%VAR%</c>, <c>$env:VAR</c>, and bare <c>$VAR</c>.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class EnvironmentReferenceExpander
    {
        #region Public-Methods

        /// <summary>
        /// Expands environment variable references in the form <c>${VAR_NAME}</c> within the given string.
        /// </summary>
        /// <param name="value">The input string potentially containing <c>${VAR_NAME}</c> patterns.</param>
        /// <returns>The string with all recognized environment variable references replaced.</returns>
        public static string Expand(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            string expanded = Regex.Replace(value, @"%([A-Za-z_][A-Za-z0-9_]*)%", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            });

            expanded = Regex.Replace(expanded, @"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            });

            expanded = Regex.Replace(expanded, @"\$env:([A-Za-z_][A-Za-z0-9_]*)", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            });

            expanded = Regex.Replace(expanded, @"\$(?!env:)([A-Za-z_][A-Za-z0-9_]*)\b", static (Match match) =>
            {
                string varName = match.Groups[1].Value;
                string? envValue = Environment.GetEnvironmentVariable(varName);
                return envValue ?? match.Value;
            }, RegexOptions.IgnoreCase);

            return expanded;
        }

        /// <summary>
        /// Lists the environment variables referenced by <c>${VAR}</c>, <c>%VAR%</c>, or <c>$env:VAR</c> in a
        /// value that are not set, so the value would keep the literal reference after expansion. Bare
        /// <c>$VAR</c> is not reported because a literal secret may legitimately contain a <c>$</c>.
        /// </summary>
        /// <param name="value">The value as written in configuration (before or after expansion).</param>
        /// <returns>The distinct unset variable names in order of appearance; empty when none.</returns>
        public static List<string> FindUnresolved(string? value)
        {
            List<string> missing = new List<string>();
            if (string.IsNullOrEmpty(value))
            {
                return missing;
            }

            foreach (Match match in Regex.Matches(value, @"\$\{([A-Za-z_][A-Za-z0-9_]*)\}|%([A-Za-z_][A-Za-z0-9_]*)%|\$env:([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.IgnoreCase))
            {
                string varName = match.Groups[1].Success
                    ? match.Groups[1].Value
                    : (match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value);
                if (Environment.GetEnvironmentVariable(varName) == null
                    && !missing.Contains(varName, StringComparer.Ordinal))
                {
                    missing.Add(varName);
                }
            }

            return missing;
        }

        /// <summary>
        /// Checks that every endpoint value sent to the provider (the API key, header values, API version,
        /// project, and region) resolves fully, so an unset variable is reported by name instead of being
        /// sent as a literal <c>${VAR}</c> credential.
        /// </summary>
        /// <param name="endpoint">The endpoint to check.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is null.</exception>
        /// <exception cref="UnresolvedEnvironmentReferenceException">Thrown for the first value that references an unset variable.</exception>
        public static void Validate(EndpointConfig endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));

            ThrowIfUnresolved(endpoint, "apiKey", endpoint.ApiKey);
            if (endpoint.Headers != null)
            {
                foreach (KeyValuePair<string, string> header in endpoint.Headers)
                {
                    ThrowIfUnresolved(endpoint, "headers." + header.Key, header.Value);
                }
            }

            ThrowIfUnresolved(endpoint, "apiVersion", endpoint.ApiVersion);
            ThrowIfUnresolved(endpoint, "project", endpoint.Project);
            ThrowIfUnresolved(endpoint, "region", endpoint.Region);
        }

        /// <summary>
        /// Normalizes a user-provided environment variable reference into the canonical <c>${VAR_NAME}</c> form.
        /// Accepts bare names as well as <c>${VAR}</c>, <c>%VAR%</c>, <c>$VAR</c>, and <c>$env:VAR</c>.
        /// </summary>
        /// <param name="value">The user-provided environment variable reference.</param>
        /// <param name="normalizedReference">The normalized canonical reference when parsing succeeds.</param>
        /// <returns>True when the input could be interpreted as an environment variable reference.</returns>
        public static bool TryNormalizeReference(string value, out string normalizedReference)
        {
            normalizedReference = string.Empty;

            if (!TryExtractEnvironmentVariableName(value, allowBareName: true, out string variableName))
            {
                return false;
            }

            normalizedReference = "${" + variableName + "}";
            return true;
        }

        /// <summary>
        /// Attempts to extract an environment variable name from a stored explicit reference.
        /// Supports <c>${VAR}</c>, <c>%VAR%</c>, and <c>$env:VAR</c>.
        /// </summary>
        /// <param name="value">The stored value to inspect.</param>
        /// <param name="variableName">The extracted variable name when parsing succeeds.</param>
        /// <returns>True when an explicit environment reference was found.</returns>
        public static bool TryGetVariableName(string value, out string variableName)
        {
            return TryExtractEnvironmentVariableName(value, allowBareName: false, out variableName);
        }

        #endregion

        #region Private-Methods

        private static void ThrowIfUnresolved(EndpointConfig endpoint, string fieldName, string? value)
        {
            List<string> missing = FindUnresolved(value);
            if (missing.Count > 0)
            {
                throw new UnresolvedEnvironmentReferenceException(endpoint.Name, fieldName, missing);
            }
        }

        private static bool TryExtractEnvironmentVariableName(string value, bool allowBareName, out string variableName)
        {
            variableName = string.Empty;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            string trimmed = value.Trim();

            Match canonicalMatch = Regex.Match(trimmed, @"^\$\{([A-Za-z_][A-Za-z0-9_]*)\}$");
            if (canonicalMatch.Success)
            {
                variableName = canonicalMatch.Groups[1].Value;
                return true;
            }

            Match windowsMatch = Regex.Match(trimmed, @"^%([A-Za-z_][A-Za-z0-9_]*)%$");
            if (windowsMatch.Success)
            {
                variableName = windowsMatch.Groups[1].Value;
                return true;
            }

            Match powerShellMatch = Regex.Match(trimmed, @"^\$env:([A-Za-z_][A-Za-z0-9_]*)$", RegexOptions.IgnoreCase);
            if (powerShellMatch.Success)
            {
                variableName = powerShellMatch.Groups[1].Value;
                return true;
            }

            Match posixMatch = Regex.Match(trimmed, @"^\$([A-Za-z_][A-Za-z0-9_]*)$");
            if (posixMatch.Success)
            {
                variableName = posixMatch.Groups[1].Value;
                return true;
            }

            if (allowBareName && Regex.IsMatch(trimmed, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                variableName = trimmed;
                return true;
            }

            return false;
        }

        #endregion
    }
}
