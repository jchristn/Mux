namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Setup;

    /// <summary>
    /// Release versions, <c>SHA256SUMS</c> parsing, and archive names.
    /// </summary>
    public static class UpdateParsingCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("VersionParsing", "Versions parse with or without v, build metadata, and a two-part form", () =>
            {
                MuxAssert.AreEqual("3.1.0", ReleaseVersion.Parse("3.1.0").ToString(), "plain");
                MuxAssert.AreEqual("3.1.0", ReleaseVersion.Parse("v3.1.0").ToString(), "v");
                MuxAssert.AreEqual("3.1.0", ReleaseVersion.Parse(" V3.1.0+abc ").ToString(), "build and spaces");
                MuxAssert.AreEqual("3.2.0", ReleaseVersion.Parse("3.2").ToString(), "two parts");
                MuxAssert.AreEqual("3.2.0-beta.1", ReleaseVersion.Parse("3.2.0-beta.1").ToString(), "pre-release");
                foreach (string bad in new[] { "", " ", "3", "3.1.0.0", "a.b.c", "3.-1.0", "3.1.0-", "3.1.0-bad space", "3..0", "../3.1.0", "3.1.0/x" })
                {
                    MuxAssert.IsFalse(ReleaseVersion.TryParse(bad, out ReleaseVersion? _), "rejects '" + bad + "'");
                }

                MuxAssert.IsFalse(ReleaseVersion.TryParse(null, out ReleaseVersion? _), "null");
                MuxAssert.Throws<FormatException>(() => ReleaseVersion.Parse("nope"), "Parse throws");
            });
            add("VersionOrdering", "Versions order numerically, and a pre-release sorts before its release", () =>
            {
                List<string> ordered = new List<string> { "2.9.9", "3.0.0-alpha", "3.0.0-alpha.1", "3.0.0-alpha.beta", "3.0.0-beta", "3.0.0-beta.2", "3.0.0-beta.11", "3.0.0-rc.1", "3.0.0", "3.0.1", "3.1.0", "3.10.0", "10.0.0" };
                for (int i = 0; i < ordered.Count - 1; i++)
                {
                    MuxAssert.IsTrue(ReleaseVersion.Parse(ordered[i + 1]).IsNewerThan(ReleaseVersion.Parse(ordered[i])), ordered[i + 1] + " > " + ordered[i]);
                    MuxAssert.IsFalse(ReleaseVersion.Parse(ordered[i]).IsNewerThan(ReleaseVersion.Parse(ordered[i + 1])), ordered[i] + " not > " + ordered[i + 1]);
                }

                MuxAssert.AreEqual(0, ReleaseVersion.Parse("3.1.0").CompareTo(ReleaseVersion.Parse("v3.1.0+x")), "equal ignoring v and build");
                MuxAssert.IsTrue(ReleaseVersion.Parse("0.0.1").IsNewerThan(null), "newer than unknown");
            });
            add("ChecksumManifest", "SHA256SUMS parses sha256sum output: binary marks, CRLF, upper-case hex, junk lines", () =>
            {
                string a = new string('a', 64);
                string b = new string('B', 64);
                string text = a + "  mux-3.1.0-linux-x64.tar.gz\r\n" + b + " *mux-3.1.0-win-x64.zip\r\n# comment\nnot a line\n" + new string('c', 63) + "  short.txt\n" + new string('g', 64) + "  nothex.txt\n";
                ChecksumManifest manifest = ChecksumManifest.Parse(text);
                MuxAssert.AreEqual(2, manifest.Count, "two entries");
                MuxAssert.IsTrue(manifest.TryGet("mux-3.1.0-linux-x64.tar.gz", out string? first), "text mode");
                MuxAssert.AreEqual(a, first, "hash");
                MuxAssert.IsTrue(manifest.TryGet("mux-3.1.0-win-x64.zip", out string? second), "binary mode");
                MuxAssert.AreEqual(new string('b', 64), second, "lower-cased");
                MuxAssert.IsFalse(manifest.TryGet("short.txt", out string? _), "short hash ignored");
                MuxAssert.IsFalse(manifest.TryGet("MUX-3.1.0-LINUX-X64.TAR.GZ", out string? _), "names are case-sensitive");
            });
            add("ChecksumDuplicates", "A name listed twice must agree; conflicting hashes are refused", () =>
            {
                string a = new string('a', 64);
                MuxAssert.AreEqual(1, ChecksumManifest.Parse(a + "  x\n" + a + "  x\n").Count, "same twice is fine");
                MuxAssert.Throws<UpdateVerificationException>(() => ChecksumManifest.Parse(a + "  x\n" + new string('b', 64) + "  x\n"), "conflict");
            });
            add("ArchiveNames", "Archive names match the installers: .zip on Windows, .tar.gz elsewhere", () =>
            {
                MuxAssert.AreEqual("mux-3.1.0-linux-x64.tar.gz", RuntimeIds.ArchiveName("3.1.0", "linux-x64"), "linux");
                MuxAssert.AreEqual("mux-3.1.0-osx-arm64.tar.gz", RuntimeIds.ArchiveName("3.1.0", "osx-arm64"), "mac");
                MuxAssert.AreEqual("mux-3.1.0-win-arm64.zip", RuntimeIds.ArchiveName("3.1.0", "win-arm64"), "windows");
                string current = RuntimeIds.Current();
                MuxAssert.IsTrue(current == "osx-arm64" || current == "osx-x64" || current == "linux-x64" || current == "linux-arm64" || current == "win-x64" || current == "win-arm64", "current rid is a release rid: " + current);
            });
        }

        #endregion
    }
}
