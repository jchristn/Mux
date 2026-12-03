namespace Mux.Core.Security
{
    using System;
    using System.Security.Cryptography;
    using System.Text;

    /// <summary>
    /// Compares shared secrets (API keys, bearer tokens) in constant time. Both values are hashed with SHA-256 first, so
    /// the comparison takes the same time whatever the lengths or the position of the first differing character. The
    /// REST server, the WebSocket bridge, and the MCP server all use this one comparer.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class SecretComparer
    {
        #region Public-Methods

        /// <summary>
        /// Whether a presented secret equals the expected one.
        /// </summary>
        /// <param name="presented">The value the caller sent. Null or empty never matches.</param>
        /// <param name="expected">The configured secret. Null or empty never matches.</param>
        /// <returns>True when both are non-empty and equal (ordinal, case-sensitive).</returns>
        public static bool Equal(string? presented, string? expected)
        {
            if (String.IsNullOrEmpty(presented) || String.IsNullOrEmpty(expected)) return false;
            byte[] a = SHA256.HashData(Encoding.UTF8.GetBytes(presented));
            byte[] b = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
            return CryptographicOperations.FixedTimeEquals(a, b);
        }

        #endregion
    }
}
