namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using System.Formats.Tar;
    using System.IO;
    using System.IO.Compression;
    using System.Security.Cryptography;
    using System.Text;
    using Mux.Core.Setup;

    /// <summary>
    /// Builds signed releases on a <see cref="ReleaseFeedServer"/> and fake one-line installs in temp folders.
    /// </summary>
    public static class UpdateTestSupport
    {
        #region Public-Members

        /// <summary>The runtime identifier the Unix-style tests install.</summary>
        public const string UnixRid = "linux-x64";

        /// <summary>The runtime identifier the Windows-style tests install.</summary>
        public const string WindowsRid = "win-x64";

        #endregion

        #region Public-Methods

        /// <summary>
        /// A fresh temp folder.
        /// </summary>
        /// <returns>The path.</returns>
        public static string TempFolder()
        {
            string path = Path.Combine(Path.GetTempPath(), "mux-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        /// <summary>
        /// Delete a temp folder, ignoring failures.
        /// </summary>
        /// <param name="path">The folder.</param>
        public static void Cleanup(string path)
        {
            try { Directory.Delete(path, true); } catch (Exception) { }
        }

        /// <summary>
        /// A <c>.tar.gz</c> holding <c>mux</c> (executable) and the extra files.
        /// </summary>
        /// <param name="muxContent">The <c>mux</c> file's text, or null to leave it out.</param>
        /// <param name="extra">More files by name, or null.</param>
        /// <returns>The archive bytes.</returns>
        public static byte[] TarGz(string? muxContent, Dictionary<string, string>? extra = null)
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (GZipStream gzip = new GZipStream(output, CompressionLevel.Fastest, true))
                using (TarWriter tar = new TarWriter(gzip, TarEntryFormat.Pax, false))
                {
                    if (muxContent != null) AddTarFile(tar, "mux", muxContent, (UnixFileMode)0x1ED);
                    if (extra != null) foreach (KeyValuePair<string, string> pair in extra) AddTarFile(tar, pair.Key, pair.Value, (UnixFileMode)0x1A4);
                }

                return output.ToArray();
            }
        }

        /// <summary>
        /// A <c>.zip</c> holding <c>mux.exe</c> and the extra files.
        /// </summary>
        /// <param name="muxContent">The <c>mux.exe</c> file's text.</param>
        /// <param name="extra">More files by name, or null.</param>
        /// <returns>The archive bytes.</returns>
        public static byte[] Zip(string muxContent, Dictionary<string, string>? extra = null)
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (ZipArchive zip = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    AddZipFile(zip, "mux.exe", muxContent);
                    if (extra != null) foreach (KeyValuePair<string, string> pair in extra) AddZipFile(zip, pair.Key, pair.Value);
                }

                return output.ToArray();
            }
        }

        /// <summary>
        /// The <c>sha256sum</c> line for bytes.
        /// </summary>
        /// <param name="name">The file name.</param>
        /// <param name="content">The bytes.</param>
        /// <returns>The line, with a newline.</returns>
        public static string SumLine(string name, byte[] content)
        {
            return Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant() + "  " + name + "\n";
        }

        /// <summary>
        /// Publish a signed release: the archive, <c>SHA256SUMS</c> listing it (plus a decoy entry), and the signature.
        /// </summary>
        /// <param name="feed">The feed.</param>
        /// <param name="key">The signing key, or null to publish no signature.</param>
        /// <param name="version">The version.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <param name="archive">The archive bytes.</param>
        /// <returns>The <c>SHA256SUMS</c> bytes.</returns>
        public static byte[] Publish(ReleaseFeedServer feed, TestMinisignKey? key, string version, string rid, byte[] archive)
        {
            string asset = RuntimeIds.ArchiveName(version, rid);
            feed.Put(version, asset, archive);
            byte[] sums = Encoding.UTF8.GetBytes(SumLine("install.sh", Encoding.UTF8.GetBytes("#!/bin/sh\n")) + SumLine(asset, archive));
            feed.Put(version, UpdateTrust.ChecksumAssetName, sums);
            if (key != null) feed.Put(version, UpdateTrust.SignatureAssetName, Encoding.UTF8.GetBytes(key.Sign(sums, "mux " + version + " SHA256SUMS")));
            return sums;
        }

        /// <summary>
        /// A fake one-line install on macOS or Linux: <c>{home}/.mux/cli/{version}/mux</c>, the link
        /// <c>{home}/.local/bin/mux</c>, and <c>install.json</c>, detected the way <c>mux update</c> detects it.
        /// </summary>
        /// <param name="home">The fake home folder.</param>
        /// <param name="version">The installed version.</param>
        /// <param name="baseUrl">The recorded release base URL.</param>
        /// <returns>The detected install.</returns>
        public static InstallInfo UnixInstall(string home, string version, string baseUrl)
        {
            string root = Path.Combine(home, ".mux", "cli");
            string versionDir = Path.Combine(root, version);
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, "mux"), "old " + version);
            string bin = Path.Combine(home, ".local", "bin");
            Directory.CreateDirectory(bin);
            File.CreateSymbolicLink(Path.Combine(bin, "mux"), Path.Combine(versionDir, "mux"));
            new InstallRecord { Method = InstallRecord.InstallScriptMethod, Version = version, Rid = UnixRid, BinDir = bin, VersionDir = versionDir, BaseUrl = baseUrl }.Save(Path.Combine(root, InstallRecord.FileName));
            return InstallDetector.Detect(new InstallProbe { ProcessPath = Path.Combine(bin, "mux"), HomeDirectory = home, IsWindows = false, GetEnvironment = name => null });
        }

        /// <summary>
        /// A fake one-line install on Windows: <c>mux.exe</c>, a library, and <c>install.json</c> in one folder.
        /// </summary>
        /// <param name="folder">The install folder.</param>
        /// <param name="version">The installed version.</param>
        /// <param name="baseUrl">The recorded release base URL.</param>
        /// <returns>The detected install.</returns>
        public static InstallInfo WindowsInstall(string folder, string version, string baseUrl)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "mux.exe"), "old " + version);
            File.WriteAllText(Path.Combine(folder, "gone.dll"), "only in the old version");
            new InstallRecord { Method = InstallRecord.InstallScriptMethod, Version = version, Rid = WindowsRid, BinDir = folder, VersionDir = folder, BaseUrl = baseUrl }.Save(Path.Combine(folder, InstallRecord.FileName));
            return InstallDetector.Detect(new InstallProbe { ProcessPath = Path.Combine(folder, "mux.exe"), HomeDirectory = folder, IsWindows = true, GetEnvironment = name => null });
        }

        /// <summary>
        /// Update service options for a feed and install, with a test key.
        /// </summary>
        /// <param name="install">The install.</param>
        /// <param name="currentVersion">The running version.</param>
        /// <param name="feed">The feed.</param>
        /// <param name="key">The trusted key.</param>
        /// <returns>The options.</returns>
        public static UpdateServiceOptions Options(InstallInfo install, string currentVersion, ReleaseFeedServer feed, MinisignPublicKey key)
        {
            return new UpdateServiceOptions
            {
                Install = install,
                CurrentVersion = currentVersion,
                BaseUrl = feed.BaseUrl,
                TrustedKey = key,
                GetEnvironment = name => null
            };
        }

        /// <summary>
        /// The names of the entries in a folder, sorted.
        /// </summary>
        /// <param name="folder">The folder.</param>
        /// <returns>The names.</returns>
        public static List<string> Names(string folder)
        {
            List<string> names = new List<string>();
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder)) names.Add(Path.GetFileName(entry));
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        #endregion

        #region Private-Methods

        private static void AddTarFile(TarWriter tar, string name, string content, UnixFileMode mode)
        {
            PaxTarEntry entry = new PaxTarEntry(TarEntryType.RegularFile, name);
            entry.Mode = mode;
            entry.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content));
            tar.WriteEntry(entry);
        }

        private static void AddZipFile(ZipArchive zip, string name, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(name);
            using (Stream stream = entry.Open())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(content);
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        #endregion
    }
}
