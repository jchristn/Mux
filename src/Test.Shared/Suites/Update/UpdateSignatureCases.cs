namespace Test.Shared.Suites.Update
{
    using System;
    using System.Text;
    using Mux.Core.Setup;
    using Test.Shared.Support;

    /// <summary>
    /// Minisign key and signature parsing and verification, including fixtures made by an independent implementation
    /// and one signed with the real release key.
    /// </summary>
    public static class UpdateSignatureCases
    {
        #region Private-Members

        // Made with a separate Python implementation of the minisign format (cryptography + hashlib.blake2b), so the
        // C# verifier is checked against bytes it did not produce. The trusted comment carries tabs, as minisign's does.
        private const string FixturePublicKey = "untrusted comment: minisign public key 657451F17ED9B22A\nRWQqstl+8VF0ZdDLZ5ratOP1f68OpwIh3a2fXWrGJkK493eV7UQhYle0\n";
        private const string FixtureMessage = "aaaa  mux-9.9.9-linux-x64.tar.gz\n";
        private const string FixturePrehashed = "untrusted comment: signature from minisign secret key\nRUQqstl+8VF0ZdK+bqjYr04rXRS1fGuMMWuTnF3H5nRPVCaWTGZPNgUl+j/fLqq3yZlF6+RkvkvQ3127iR8z3qxTD2iZaErrYQw=\ntrusted comment: timestamp:1766400000\tfile:SHA256SUMS\thashed\nEskOoPGfFBXLt6wq2NbZfZUB1h4WOCVdJwZSaGsjl65LmAUcFrXKL8JMsfco+9MVwpL+CTwZwX2M5Ub6gIPaCQ==\n";
        private const string FixtureLegacy = "untrusted comment: legacy\nRWQqstl+8VF0ZVw8DOKVGZ3Gil+1JFOVSweXp8jYW4USRUgXv2/V0PLqI9J0/mUM5f8CHLGwMe0D7JacTZNvrqp7NEfHPTnMsAA=\ntrusted comment: legacy comment\npk6OceXxaGtvNqSIMKgltUNIWe/CmWyuVZz8mkBlcGDoE2sGvAH/KowVZXxDmD/WaT6Lg+75qUPh4D5K5ZXBBw==\n";

        // Signed with the release secret key the owner holds, so the key built into mux is proven to be its pair.
        private const string ReleaseKeyMessage = "mux release key check\n";
        private const string ReleaseKeySignature = "untrusted comment: signature from minisign secret key\nRUQvSl03wtuNb8oA98fKCv8Ay3VPW/JG+bjZzJvHO/xV512u9MPc7PMqwJbGZd+4UheZOQZBAqyXhVCPWpjjz0hjOySrVMDk8wU=\ntrusted comment: mux release key check\nS0qx+QP0woiMnoLjchU8TMdcLuav3LAXpbZQfmjKaozIA4Z6jjrN9F7/aNMHO7y+uOcQDKaLVC75T0Zyo+1IAA==\n";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("GoodPrehashed", "A prehashed (ED) signature, the minisign default, verifies", () =>
            {
                TestMinisignKey key = new TestMinisignKey();
                byte[] message = Encoding.UTF8.GetBytes("abc  mux-3.1.0-linux-x64.tar.gz\n");
                MinisignSignature signature = MinisignSignature.Parse(key.Sign(message));
                MuxAssert.IsTrue(signature.Prehashed, "ED");
                MinisignVerifier.Verify(message, signature, key.PublicKey);
            });
            add("GoodLegacy", "A legacy (Ed) signature over the raw file verifies", () =>
            {
                TestMinisignKey key = new TestMinisignKey();
                byte[] message = Encoding.UTF8.GetBytes("legacy");
                MinisignSignature signature = MinisignSignature.Parse(key.Sign(message, "c", prehashed: false));
                MuxAssert.IsFalse(signature.Prehashed, "Ed");
                MinisignVerifier.Verify(message, signature, key.PublicKey);
            });
            add("IndependentFixture", "Signatures made by an independent minisign implementation verify, prehashed and legacy", () =>
            {
                MinisignPublicKey key = MinisignPublicKey.Parse(FixturePublicKey);
                MuxAssert.AreEqual("657451F17ED9B22A", key.KeyIdHex, "key id printed as minisign does");
                byte[] message = Encoding.UTF8.GetBytes(FixtureMessage);
                MinisignSignature prehashed = MinisignSignature.Parse(FixturePrehashed);
                MuxAssert.AreEqual("timestamp:1766400000\tfile:SHA256SUMS\thashed", prehashed.TrustedComment, "tabs kept in the trusted comment");
                MinisignVerifier.Verify(message, prehashed, key);
                MinisignVerifier.Verify(message, MinisignSignature.Parse(FixtureLegacy), key);
                MinisignVerifier.Verify(message, MinisignSignature.Parse(FixturePrehashed.Replace("\n", "\r\n")), key);
            });
            add("ReleaseKeyPair", "The key built into mux verifies a file signed with the release secret key", () =>
            {
                MinisignVerifier.Verify(Encoding.UTF8.GetBytes(ReleaseKeyMessage), MinisignSignature.Parse(ReleaseKeySignature), UpdateTrust.PublicKey);
                MuxAssert.AreEqual(UpdateTrust.KeyIdHex, UpdateTrust.PublicKey.KeyIdHex, "the constant names the key");
            });
            add("PublishedKeyMatches", "SECURITY.md publishes the same key mux trusts", () =>
            {
                string security = RepositoryRoot.ReadText("SECURITY.md");
                string line = UpdateTrust.PublicKeyText.Split('\n')[1];
                MuxAssert.Contains(line, security, "public key line");
                MuxAssert.Contains(UpdateTrust.KeyIdHex, security, "key id");
            });
            add("TamperedMessage", "A changed file fails verification", () =>
            {
                TestMinisignKey key = new TestMinisignKey();
                MinisignSignature signature = MinisignSignature.Parse(key.Sign(Encoding.UTF8.GetBytes("original")));
                UpdateVerificationException ex = MuxAssert.Throws<UpdateVerificationException>(() => MinisignVerifier.Verify(Encoding.UTF8.GetBytes("originaL"), signature, key.PublicKey), "tampered");
                MuxAssert.Contains("does not match", ex.Message, "explains");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignVerifier.Verify(Encoding.UTF8.GetBytes(FixtureMessage + " "), MinisignSignature.Parse(FixturePrehashed), MinisignPublicKey.Parse(FixturePublicKey)), "fixture tampered");
            });
            add("WrongKeyId", "A signature from a different key is refused, naming both key ids", () =>
            {
                TestMinisignKey signer = new TestMinisignKey();
                TestMinisignKey trusted = new TestMinisignKey();
                byte[] message = Encoding.UTF8.GetBytes("m");
                UpdateVerificationException ex = MuxAssert.Throws<UpdateVerificationException>(() => MinisignVerifier.Verify(message, MinisignSignature.Parse(signer.Sign(message)), trusted.PublicKey), "wrong key");
                MuxAssert.Contains(signer.PublicKey.KeyIdHex, ex.Message, "signer id");
                MuxAssert.Contains(trusted.PublicKey.KeyIdHex, ex.Message, "trusted id");
            });
            add("ForgedKeyId", "A different key that copies the trusted key id still fails", () =>
            {
                TestMinisignKey trusted = new TestMinisignKey();
                TestMinisignKey forger = new TestMinisignKey(trusted.PublicKey.KeyId);
                byte[] message = Encoding.UTF8.GetBytes("m");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignVerifier.Verify(message, MinisignSignature.Parse(forger.Sign(message)), trusted.PublicKey), "forged");
            });
            add("TamperedTrustedComment", "Changing the trusted comment breaks the global signature", () =>
            {
                TestMinisignKey key = new TestMinisignKey();
                byte[] message = Encoding.UTF8.GetBytes("m");
                string text = key.Sign(message, "mux 3.1.0 SHA256SUMS").Replace("mux 3.1.0", "mux 9.9.9", StringComparison.Ordinal);
                UpdateVerificationException ex = MuxAssert.Throws<UpdateVerificationException>(() => MinisignVerifier.Verify(message, MinisignSignature.Parse(text), key.PublicKey), "comment");
                MuxAssert.Contains("trusted comment", ex.Message, "explains");
            });
            add("MalformedSignatures", "Short, non-base64, wrong-length, and unknown-algorithm signatures are refused", () =>
            {
                TestMinisignKey key = new TestMinisignKey();
                string good = key.Sign(Encoding.UTF8.GetBytes("m"));
                string[] lines = good.Split('\n');
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse(""), "empty");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse(lines[0] + "\n" + lines[1] + "\n"), "two lines");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse(lines[0] + "\n!!!notbase64\n" + lines[2] + "\n" + lines[3]), "bad base64");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse(lines[0] + "\n" + Convert.ToBase64String(new byte[10]) + "\n" + lines[2] + "\n" + lines[3]), "short");
                byte[] raw = Convert.FromBase64String(lines[1]);
                raw[1] = (byte)'X';
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse(lines[0] + "\n" + Convert.ToBase64String(raw) + "\n" + lines[2] + "\n" + lines[3]), "algorithm");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse("no comment\n" + lines[1] + "\n" + lines[2] + "\n" + lines[3]), "no untrusted comment");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse(lines[0] + "\n" + lines[1] + "\nnot trusted\n" + lines[3]), "no trusted comment");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignSignature.Parse(lines[0] + "\n" + lines[1] + "\n" + lines[2] + "\n" + Convert.ToBase64String(new byte[12])), "short global");
            });
            add("PublicKeyParsing", "Public keys parse from the file or the bare line, round-trip, and reject bad input", () =>
            {
                TestMinisignKey key = new TestMinisignKey();
                string file = key.PublicKey.ToFileText();
                MuxAssert.Contains("untrusted comment: minisign public key " + key.PublicKey.KeyIdHex, file, "comment");
                MinisignPublicKey fromFile = MinisignPublicKey.Parse(file);
                MinisignPublicKey fromLine = MinisignPublicKey.Parse(file.Split('\n')[1]);
                MuxAssert.AreEqual(Convert.ToBase64String(key.PublicKey.PublicKey), Convert.ToBase64String(fromFile.PublicKey), "file");
                MuxAssert.AreEqual(key.PublicKey.KeyIdHex, fromLine.KeyIdHex, "line");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignPublicKey.Parse(Convert.ToBase64String(new byte[41])), "length");
                byte[] raw = Convert.FromBase64String(file.Split('\n')[1]);
                raw[1] = (byte)'D';
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignPublicKey.Parse(Convert.ToBase64String(raw)), "algorithm");
                MuxAssert.Throws<UpdateVerificationException>(() => MinisignPublicKey.Parse("untrusted comment: only"), "no key line");
                MuxAssert.Throws<ArgumentException>(() => MinisignPublicKey.FromParts(new byte[7], new byte[32]), "short id");
                MuxAssert.Throws<ArgumentException>(() => MinisignPublicKey.FromParts(new byte[8], new byte[31]), "short key");
            });
            add("KeyIdHexIsLittleEndian", "Key ids print as minisign prints them (little-endian, upper-case hex)", () =>
            {
                MuxAssert.AreEqual("0807060504030201", MinisignFormat.KeyIdHex(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }), "order");
                MuxAssert.Throws<ArgumentException>(() => MinisignFormat.KeyIdHex(new byte[3]), "length");
            });
            add("ReturnedArraysAreCopies", "Keys and signatures hand out copies, so callers cannot change them", () =>
            {
                TestMinisignKey key = new TestMinisignKey();
                byte[] message = Encoding.UTF8.GetBytes("m");
                MinisignSignature signature = MinisignSignature.Parse(key.Sign(message));
                signature.Signature[0] ^= 0xFF;
                key.PublicKey.PublicKey[0] ^= 0xFF;
                MinisignVerifier.Verify(message, signature, key.PublicKey);
            });
        }

        #endregion
    }
}
