namespace Mux.Core.Setup
{
    /// <summary>
    /// The minisign public key mux trusts for release signatures. Every release's <c>SHA256SUMS</c> is signed with
    /// the matching secret key into <c>SHA256SUMS.minisig</c>; <c>mux update</c> refuses a release whose signature
    /// does not verify against this key. The same key is published in <c>SECURITY.md</c>.
    /// <para>Thread safety: immutable; safe to share.</para>
    /// </summary>
    public static class UpdateTrust
    {
        #region Public-Members

        /// <summary>The trusted key's id, as minisign prints it.</summary>
        public const string KeyIdHex = "6F8DDBC2375D4A2F";

        /// <summary>The trusted key in <c>minisign.pub</c> form.</summary>
        public const string PublicKeyText =
            "untrusted comment: minisign public key 6F8DDBC2375D4A2F\n" +
            "RWQvSl03wtuNbxtGrEDcrmQURRbmzoxEP1INvNmAD49iZYR7YuU+AS+M\n";

        /// <summary>The name of the signature asset next to <c>SHA256SUMS</c> in every release.</summary>
        public const string SignatureAssetName = "SHA256SUMS.minisig";

        /// <summary>The name of the checksum list in every release.</summary>
        public const string ChecksumAssetName = "SHA256SUMS";

        /// <summary>The parsed trusted key.</summary>
        public static MinisignPublicKey PublicKey
        {
            get => _PublicKey;
        }

        #endregion

        #region Private-Members

        private static readonly MinisignPublicKey _PublicKey = MinisignPublicKey.Parse(PublicKeyText);

        #endregion
    }
}
