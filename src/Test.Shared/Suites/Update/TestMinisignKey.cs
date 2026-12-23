namespace Test.Shared.Suites.Update
{
    using System;
    using System.Security.Cryptography;
    using System.Text;
    using Mux.Core.Setup;
    using Org.BouncyCastle.Math.EC.Rfc8032;

    /// <summary>
    /// A throwaway minisign key pair for tests: signs files the way <c>minisign -S</c> does (prehashed <c>ED</c> by
    /// default, legacy <c>Ed</c> on request).
    /// </summary>
    public sealed class TestMinisignKey
    {
        #region Public-Members

        /// <summary>The public half.</summary>
        public MinisignPublicKey PublicKey { get; }

        #endregion

        #region Private-Members

        private readonly byte[] _Seed;
        private readonly byte[] _KeyId;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Generate a new key pair.
        /// </summary>
        /// <param name="keyId">The 8-byte key id, or null for a random one.</param>
        public TestMinisignKey(byte[]? keyId = null)
        {
            _Seed = RandomNumberGenerator.GetBytes(32);
            _KeyId = keyId ?? RandomNumberGenerator.GetBytes(8);
            byte[] publicKey = new byte[32];
            Ed25519.GeneratePublicKey(_Seed, 0, publicKey, 0);
            PublicKey = MinisignPublicKey.FromParts(_KeyId, publicKey);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Sign bytes into <c>.minisig</c> text.
        /// </summary>
        /// <param name="message">The bytes.</param>
        /// <param name="trustedComment">The trusted comment.</param>
        /// <param name="prehashed">True for <c>ED</c> (the minisign default), false for legacy <c>Ed</c>.</param>
        /// <returns>The signature file text.</returns>
        public string Sign(byte[] message, string trustedComment = "timestamp:1766400000\tfile:SHA256SUMS\thashed", bool prehashed = true)
        {
            byte[] signed = prehashed ? MinisignVerifier.Blake2b512(message) : message;
            byte[] signature = new byte[64];
            Ed25519.Sign(_Seed, 0, signed, 0, signed.Length, signature, 0);
            byte[] comment = Encoding.UTF8.GetBytes(trustedComment);
            byte[] globalMessage = new byte[64 + comment.Length];
            Buffer.BlockCopy(signature, 0, globalMessage, 0, 64);
            Buffer.BlockCopy(comment, 0, globalMessage, 64, comment.Length);
            byte[] global = new byte[64];
            Ed25519.Sign(_Seed, 0, globalMessage, 0, globalMessage.Length, global, 0);

            byte[] line = new byte[74];
            line[0] = (byte)'E';
            line[1] = prehashed ? (byte)'D' : (byte)'d';
            Buffer.BlockCopy(_KeyId, 0, line, 2, 8);
            Buffer.BlockCopy(signature, 0, line, 10, 64);
            return "untrusted comment: signature from minisign secret key\n" + Convert.ToBase64String(line) + "\ntrusted comment: " + trustedComment + "\n" + Convert.ToBase64String(global) + "\n";
        }

        #endregion
    }
}
