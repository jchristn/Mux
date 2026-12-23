namespace Mux.Core.Setup
{
    using System;
    using System.Globalization;

    /// <summary>
    /// A minisign public key: the 2-byte algorithm id <c>Ed</c>, an 8-byte key id, and a 32-byte Ed25519 public key,
    /// stored base64-encoded on the second line of a <c>minisign.pub</c> file.
    /// <para>Thread safety: immutable; safe to share.</para>
    /// </summary>
    public sealed class MinisignPublicKey
    {
        #region Public-Members

        /// <summary>The 8-byte key id, in file order. Never null.</summary>
        public byte[] KeyId
        {
            get => (byte[])_KeyId.Clone();
        }

        /// <summary>The 32-byte Ed25519 public key. Never null.</summary>
        public byte[] PublicKey
        {
            get => (byte[])_PublicKey.Clone();
        }

        /// <summary>The key id as minisign prints it: 16 upper-case hex digits of the little-endian value.</summary>
        public string KeyIdHex
        {
            get => MinisignFormat.KeyIdHex(_KeyId);
        }

        #endregion

        #region Private-Members

        private readonly byte[] _KeyId;
        private readonly byte[] _PublicKey;

        #endregion

        #region Constructors-and-Factories

        private MinisignPublicKey(byte[] keyId, byte[] publicKey)
        {
            _KeyId = keyId;
            _PublicKey = publicKey;
        }

        /// <summary>
        /// Parse a public key from the whole <c>minisign.pub</c> text (its comment line is ignored) or from the
        /// base64 line alone.
        /// </summary>
        /// <param name="text">The key text. Required.</param>
        /// <returns>The key.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        /// <exception cref="UpdateVerificationException">The text is not a minisign Ed25519 public key.</exception>
        public static MinisignPublicKey Parse(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            string line = MinisignFormat.LastPayloadLine(text, "untrusted comment:");
            byte[] raw = MinisignFormat.DecodeBase64(line, "public key");
            if (raw.Length != 42) throw new UpdateVerificationException("The public key is " + raw.Length.ToString(CultureInfo.InvariantCulture) + " bytes; a minisign public key is 42.");
            if (raw[0] != (byte)'E' || raw[1] != (byte)'d') throw new UpdateVerificationException("The public key is not a minisign Ed25519 key (its algorithm id is not Ed).");
            return new MinisignPublicKey(raw[2..10], raw[10..42]);
        }

        /// <summary>
        /// Build a key from its parts.
        /// </summary>
        /// <param name="keyId">The 8-byte key id. Required.</param>
        /// <param name="publicKey">The 32-byte Ed25519 public key. Required.</param>
        /// <returns>The key.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">An argument has the wrong length.</exception>
        public static MinisignPublicKey FromParts(byte[] keyId, byte[] publicKey)
        {
            ArgumentNullException.ThrowIfNull(keyId);
            ArgumentNullException.ThrowIfNull(publicKey);
            if (keyId.Length != 8) throw new ArgumentException("A key id is 8 bytes.", nameof(keyId));
            if (publicKey.Length != 32) throw new ArgumentException("An Ed25519 public key is 32 bytes.", nameof(publicKey));
            return new MinisignPublicKey((byte[])keyId.Clone(), (byte[])publicKey.Clone());
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The key in <c>minisign.pub</c> form: the comment line and the base64 line, each ending in a newline.
        /// </summary>
        /// <returns>The file text.</returns>
        public string ToFileText()
        {
            byte[] raw = new byte[42];
            raw[0] = (byte)'E';
            raw[1] = (byte)'d';
            Buffer.BlockCopy(_KeyId, 0, raw, 2, 8);
            Buffer.BlockCopy(_PublicKey, 0, raw, 10, 32);
            return "untrusted comment: minisign public key " + KeyIdHex + "\n" + Convert.ToBase64String(raw) + "\n";
        }

        #endregion
    }
}
