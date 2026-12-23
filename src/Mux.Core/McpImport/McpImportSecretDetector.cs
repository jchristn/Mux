namespace Mux.Core.McpImport
{
    using System;
    using System.Linq;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Decides whether a configuration value is a literal secret (an API key, token, or password) rather than an
    /// environment variable reference or ordinary setting. Judged by the variable or header name and by the shape of the
    /// value.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class McpImportSecretDetector
    {
        #region Private-Members

        private static readonly Regex _Reference = new Regex(@"\$\{[A-Za-z_][A-Za-z0-9_]*\}|\$env:[A-Za-z_][A-Za-z0-9_]*|%[A-Za-z_][A-Za-z0-9_]*%|\$[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly string[] _SecretWords = new string[] { "KEY", "APIKEY", "TOKEN", "SECRET", "PASSWORD", "PASSWD", "PWD", "PASS", "AUTH", "AUTHORIZATION", "CREDENTIAL", "CREDENTIALS", "PAT", "PRIVATE", "COOKIE", "SESSION", "BEARER", "JWT", "SIGNATURE", "CLIENTSECRET" };
        private static readonly string[] _SecretPrefixes = new string[] { "ghp_", "gho_", "ghu_", "ghs_", "ghr_", "github_pat_", "glpat-", "sk-", "sk_live_", "sk_test_", "rk_live_", "xoxb-", "xoxp-", "xoxa-", "AKIA", "ASIA", "AIza", "ya29.", "eyJ", "npm_", "pypi-", "hf_", "lin_api_", "secret_", "ntn_" };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether a value holds a literal secret.
        /// </summary>
        /// <param name="name">The variable or header name. Null is treated as blank.</param>
        /// <param name="value">The value. Null or blank is never a secret.</param>
        /// <returns>True when the value, after removing variable references and an auth scheme word, still holds text
        /// that the name or the value's shape marks as secret.</returns>
        public static bool IsSecret(string? name, string? value)
        {
            string literal = LiteralPart(value);
            if (literal.Length == 0) return false;
            if (NameLooksSecret(name)) return true;
            return ValueLooksSecret(literal);
        }

        /// <summary>
        /// Whether a value contains an environment variable reference (<c>${VAR}</c>, <c>$env:VAR</c>, <c>%VAR%</c>, or
        /// <c>$VAR</c>).
        /// </summary>
        /// <param name="value">The value. Null contains none.</param>
        /// <returns>True when a reference is present.</returns>
        public static bool HasReference(string? value)
        {
            return !string.IsNullOrEmpty(value) && _Reference.IsMatch(value!);
        }

        /// <summary>
        /// Whether a variable or header name suggests a secret (for example <c>GITHUB_TOKEN</c>, <c>X-Api-Key</c>).
        /// </summary>
        /// <param name="name">The name. Null is not secret.</param>
        /// <returns>True when a word of the name is a secret word.</returns>
        public static bool NameLooksSecret(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string upper = name!.ToUpperInvariant();
            string[] words = Regex.Split(upper, "[^A-Z0-9]+").Where(w => w.Length > 0).ToArray();
            if (words.Any(w => _SecretWords.Contains(w, StringComparer.Ordinal))) return true;
            string squashed = string.Concat(words);
            return squashed.EndsWith("APIKEY", StringComparison.Ordinal) || squashed.EndsWith("TOKEN", StringComparison.Ordinal) || squashed.EndsWith("SECRET", StringComparison.Ordinal) || squashed.EndsWith("PASSWORD", StringComparison.Ordinal);
        }

        /// <summary>
        /// Whether a literal value has the shape of a credential: a known key prefix, or a long run of letters and digits
        /// with no spaces that is not a path, URL, or ordinary word.
        /// </summary>
        /// <param name="value">The value. Null is not secret.</param>
        /// <returns>True when the value looks like a credential.</returns>
        public static bool ValueLooksSecret(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string text = value!.Trim();
            if (_SecretPrefixes.Any(p => text.StartsWith(p, StringComparison.Ordinal) && text.Length >= p.Length + 8)) return true;
            if (text.Length < 24 || text.Any(char.IsWhiteSpace)) return false;
            if (text.Contains("://", StringComparison.Ordinal) || text.StartsWith("/", StringComparison.Ordinal) || text.StartsWith("~", StringComparison.Ordinal) || text.Contains('\\')) return false;
            bool letters = text.Any(char.IsLetter);
            bool digits = text.Any(char.IsDigit);
            bool mixedCase = text.Any(char.IsUpper) && text.Any(char.IsLower);
            return letters && digits && (mixedCase || text.Length >= 32);
        }

        #endregion

        #region Private-Methods

        private static string LiteralPart(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string stripped = _Reference.Replace(value!, string.Empty).Trim();
            foreach (string scheme in new string[] { "Bearer", "Basic", "Token", "Bot" })
            {
                if (string.Equals(stripped, scheme, StringComparison.OrdinalIgnoreCase)) return string.Empty;
                if (stripped.StartsWith(scheme + " ", StringComparison.OrdinalIgnoreCase)) stripped = stripped.Substring(scheme.Length + 1).Trim();
            }

            return stripped;
        }

        #endregion
    }
}
