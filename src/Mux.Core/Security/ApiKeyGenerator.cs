namespace Mux.Core.Security
{
    using System;
    using System.Security.Cryptography;

    /// <summary>
    /// Generates local API keys and opaque tokens from the operating system's cryptographic random source.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class ApiKeyGenerator
    {
        #region Public-Members

        /// <summary>
        /// The prefix every generated local API key carries.
        /// </summary>
        public const string KeyPrefix = "mux_";

        /// <summary>
        /// Number of random characters after <see cref="KeyPrefix"/> in a generated key (40 characters from a
        /// 62-character alphabet, about 238 bits).
        /// </summary>
        public const int KeyRandomLength = 40;

        #endregion

        #region Private-Members

        private const string _Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Generate a new local API key: <see cref="KeyPrefix"/> followed by <see cref="KeyRandomLength"/> letters
        /// and digits.
        /// </summary>
        /// <returns>The key.</returns>
        public static string GenerateKey()
        {
            return KeyPrefix + RandomNumberGenerator.GetString(_Alphabet, KeyRandomLength);
        }

        /// <summary>
        /// Generate an opaque URL-safe token (lowercase hexadecimal) for bootstrap codes, session cookies, and
        /// WebSocket tickets.
        /// </summary>
        /// <param name="bytes">Random bytes in the token. Clamped to 16-64; default 32 (64 hex characters).</param>
        /// <returns>The token.</returns>
        public static string GenerateToken(int bytes = 32)
        {
            int count = Math.Clamp(bytes, 16, 64);
            return Convert.ToHexString(RandomNumberGenerator.GetBytes(count)).ToLowerInvariant();
        }

        #endregion
    }
}
