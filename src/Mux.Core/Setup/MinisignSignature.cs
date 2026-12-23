namespace Mux.Core.Setup
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    /// <summary>
    /// A parsed <c>.minisig</c> file: the untrusted comment, the signature line (algorithm <c>Ed</c> over the message
    /// itself, or <c>ED</c> over its BLAKE2b-512 hash, which <c>minisign -S</c> writes by default), the trusted
    /// comment, and the global signature over the signature and the trusted comment.
    /// <para>Thread safety: immutable; safe to share.</para>
    /// </summary>
    public sealed class MinisignSignature
    {
        #region Public-Members

        /// <summary>True for the prehashed <c>ED</c> algorithm, false for the legacy <c>Ed</c> one.</summary>
        public bool Prehashed { get; }

        /// <summary>The 8-byte id of the key that made the signature. Never null.</summary>
        public byte[] KeyId
        {
            get => (byte[])_KeyId.Clone();
        }

        /// <summary>The 64-byte Ed25519 signature. Never null.</summary>
        public byte[] Signature
        {
            get => (byte[])_Signature.Clone();
        }

        /// <summary>The trusted comment text (after <c>trusted comment: </c>). Never null; may be empty.</summary>
        public string TrustedComment { get; }

        /// <summary>The 64-byte global signature over <see cref="Signature"/> and the trusted comment. Never null.</summary>
        public byte[] GlobalSignature
        {
            get => (byte[])_GlobalSignature.Clone();
        }

        #endregion

        #region Private-Members

        private const string UntrustedPrefix = "untrusted comment:";
        private const string TrustedPrefix = "trusted comment: ";
        private readonly byte[] _KeyId;
        private readonly byte[] _Signature;
        private readonly byte[] _GlobalSignature;

        #endregion

        #region Constructors-and-Factories

        private MinisignSignature(bool prehashed, byte[] keyId, byte[] signature, string trustedComment, byte[] globalSignature)
        {
            Prehashed = prehashed;
            _KeyId = keyId;
            _Signature = signature;
            TrustedComment = trustedComment;
            _GlobalSignature = globalSignature;
        }

        /// <summary>
        /// Parse a <c>.minisig</c> file.
        /// </summary>
        /// <param name="text">The file text. Required.</param>
        /// <returns>The signature.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        /// <exception cref="UpdateVerificationException">The text is not a minisign signature.</exception>
        public static MinisignSignature Parse(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            List<string> lines = MinisignFormat.Lines(text);
            if (lines.Count < 4) throw new UpdateVerificationException("The signature file has " + lines.Count.ToString(CultureInfo.InvariantCulture) + " lines; a minisign signature has 4.");
            if (!lines[0].StartsWith(UntrustedPrefix, StringComparison.Ordinal)) throw new UpdateVerificationException("The signature file does not start with an untrusted comment.");
            if (!lines[2].StartsWith(TrustedPrefix.TrimEnd(), StringComparison.Ordinal)) throw new UpdateVerificationException("The signature file has no trusted comment line.");

            byte[] raw = MinisignFormat.DecodeBase64(lines[1], "signature");
            if (raw.Length != 74) throw new UpdateVerificationException("The signature is " + raw.Length.ToString(CultureInfo.InvariantCulture) + " bytes; a minisign signature is 74.");
            bool prehashed;
            if (raw[0] == (byte)'E' && raw[1] == (byte)'D') prehashed = true;
            else if (raw[0] == (byte)'E' && raw[1] == (byte)'d') prehashed = false;
            else throw new UpdateVerificationException("The signature uses an algorithm mux does not know (not Ed or ED).");

            byte[] global = MinisignFormat.DecodeBase64(lines[3], "global signature");
            if (global.Length != 64) throw new UpdateVerificationException("The global signature is " + global.Length.ToString(CultureInfo.InvariantCulture) + " bytes; it should be 64.");

            string trusted = lines[2].Length > TrustedPrefix.Length ? lines[2].Substring(TrustedPrefix.Length) : string.Empty;
            return new MinisignSignature(prehashed, raw[2..10], raw[10..74], trusted, global);
        }

        #endregion
    }
}
