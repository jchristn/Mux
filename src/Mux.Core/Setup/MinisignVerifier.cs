namespace Mux.Core.Setup
{
    using System;
    using System.Text;
    using Org.BouncyCastle.Crypto.Digests;
    using Org.BouncyCastle.Math.EC.Rfc8032;

    /// <summary>
    /// Checks a minisign signature the way <c>minisign -V</c> does: the key ids must match, the Ed25519 signature must
    /// cover the message (or its BLAKE2b-512 hash for <c>ED</c> signatures), and the global signature must cover the
    /// signature plus the trusted comment, so the comment (which carries the version) cannot be swapped.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class MinisignVerifier
    {
        #region Public-Methods

        /// <summary>
        /// Verify a message against a signature and a trusted key.
        /// </summary>
        /// <param name="message">The signed bytes (for a release, the <c>SHA256SUMS</c> file). Required.</param>
        /// <param name="signature">The parsed signature. Required.</param>
        /// <param name="key">The trusted public key. Required.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="UpdateVerificationException">The signature is from another key or does not verify.</exception>
        public static void Verify(byte[] message, MinisignSignature signature, MinisignPublicKey key)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(signature);
            ArgumentNullException.ThrowIfNull(key);

            string signedBy = MinisignFormat.KeyIdHex(signature.KeyId);
            if (!string.Equals(signedBy, key.KeyIdHex, StringComparison.Ordinal))
            {
                throw new UpdateVerificationException("The release was signed with key " + signedBy + ", but mux trusts only key " + key.KeyIdHex + ".");
            }

            byte[] publicKey = key.PublicKey;
            byte[] signed = signature.Prehashed ? Blake2b512(message) : message;
            if (!Ed25519.Verify(signature.Signature, 0, publicKey, 0, signed, 0, signed.Length))
            {
                throw new UpdateVerificationException("The signature does not match the file: it was changed after it was signed, or the signature is not for it.");
            }

            byte[] comment = Encoding.UTF8.GetBytes(signature.TrustedComment);
            byte[] globalMessage = new byte[64 + comment.Length];
            Buffer.BlockCopy(signature.Signature, 0, globalMessage, 0, 64);
            Buffer.BlockCopy(comment, 0, globalMessage, 64, comment.Length);
            if (!Ed25519.Verify(signature.GlobalSignature, 0, publicKey, 0, globalMessage, 0, globalMessage.Length))
            {
                throw new UpdateVerificationException("The signature's trusted comment was changed after it was signed.");
            }
        }

        /// <summary>
        /// The BLAKE2b-512 hash minisign signs for prehashed (<c>ED</c>) signatures.
        /// </summary>
        /// <param name="message">The bytes to hash. Required.</param>
        /// <returns>The 64-byte hash.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
        public static byte[] Blake2b512(byte[] message)
        {
            ArgumentNullException.ThrowIfNull(message);
            Blake2bDigest digest = new Blake2bDigest(512);
            digest.BlockUpdate(message, 0, message.Length);
            byte[] hash = new byte[64];
            digest.DoFinal(hash, 0);
            return hash;
        }

        #endregion
    }
}
