namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Setup;

    /// <summary>
    /// End-to-end updates of a fake one-line install from a signed feed on <c>127.0.0.1</c>, and every way a release
    /// is refused without changing the install.
    /// </summary>
    public static class UpdateInstallCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("EndToEndUnix", "A one-line install updates itself: signed and checked, unpacked, link switched, record updated, old versions pruned", async (CancellationToken ct) =>
            {
                await WithUnixAsync(async (home, feed, key, install) =>
                {
                    string root = Path.Combine(home, ".mux", "cli");
                    Directory.CreateDirectory(Path.Combine(root, "2.9.0"));
                    Directory.CreateDirectory(Path.Combine(root, ".staging-1.0.0-old"));
                    feed.Latest = "3.1.0";
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new 3.1.0", new Dictionary<string, string> { { "lib.txt", "library" } }));
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                    {
                        UpdateInstallResult result = await service.InstallAsync(null, ct).ConfigureAwait(false);
                        MuxAssert.IsTrue(result.Changed, "changed");
                        MuxAssert.AreEqual("3.0.0", result.PreviousVersion, "previous");
                        MuxAssert.AreEqual("3.1.0", result.Version, "version");
                        MuxAssert.AreEqual(key.PublicKey.KeyIdHex, result.SignedByKeyId, "signed by");
                        MuxAssert.AreEqual(64, result.ArchiveSha256.Length, "archive hash");
                    }

                    string link = Path.Combine(home, ".local", "bin", "mux");
                    MuxAssert.AreEqual(Path.Combine(root, "3.1.0", "mux"), new FileInfo(link).LinkTarget, "link points at the new version");
                    MuxAssert.AreEqual("new 3.1.0", File.ReadAllText(link), "new executable through the link");
                    MuxAssert.AreEqual("library", File.ReadAllText(Path.Combine(root, "3.1.0", "lib.txt")), "every file unpacked");
                    if (!OperatingSystem.IsWindows()) MuxAssert.IsTrue((File.GetUnixFileMode(Path.Combine(root, "3.1.0", "mux")) & UnixFileMode.UserExecute) != 0, "executable");
                    InstallRecord record = InstallRecord.TryLoad(Path.Combine(root, "install.json"))!;
                    MuxAssert.AreEqual("3.1.0", record.Version, "record version");
                    MuxAssert.AreEqual(Path.Combine(root, "3.1.0"), record.VersionDir, "record folder");
                    MuxAssert.AreEqual("install-script", record.Method, "still a script install");
                    List<string> names = UpdateTestSupport.Names(root);
                    MuxAssert.IsTrue(names.Contains("3.0.0"), "previous version kept for rollback");
                    MuxAssert.IsFalse(names.Contains("2.9.0"), "older version pruned");
                    MuxAssert.IsFalse(names.Exists(n => n.StartsWith(".staging-", StringComparison.Ordinal) || n.StartsWith(".download-", StringComparison.Ordinal)), "no leftovers: " + string.Join(",", names));
                }).ConfigureAwait(false);
            });
            add("AlreadyCurrent", "With nothing newer, update changes nothing and downloads no archive", async (CancellationToken ct) =>
            {
                await WithUnixAsync(async (home, feed, key, install) =>
                {
                    feed.Latest = "3.0.0";
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                    {
                        UpdateInstallResult result = await service.InstallAsync(null, ct).ConfigureAwait(false);
                        MuxAssert.IsFalse(result.Changed, "unchanged");
                        MuxAssert.AreEqual("3.0.0", result.Version, "version");
                    }

                    MuxAssert.AreEqual(0, feed.CountRequests("/download/"), "nothing downloaded");
                    feed.Latest = "2.0.0";
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                    {
                        MuxAssert.IsFalse((await service.InstallAsync(null, ct).ConfigureAwait(false)).Changed, "an older latest is not a downgrade");
                    }
                }).ConfigureAwait(false);
            });
            add("RollbackToVersion", "--version installs an older signed release", async (CancellationToken ct) =>
            {
                await WithUnixAsync(async (home, feed, key, install) =>
                {
                    UpdateTestSupport.Publish(feed, key, "2.5.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("old 2.5.0"));
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                    {
                        UpdateInstallResult result = await service.InstallAsync("v2.5.0", ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("2.5.0", result.Version, "rolled back");
                    }

                    MuxAssert.AreEqual("old 2.5.0", File.ReadAllText(Path.Combine(home, ".local", "bin", "mux")), "link switched");
                    MuxAssert.AreEqual(0, feed.CountRequests("/latest"), "an explicit version does not ask for the latest");
                }).ConfigureAwait(false);
            });
            add("UnsignedRefused", "A release with no signature is refused and the install is untouched", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, null, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                }, "not signed", ct).ConfigureAwait(false);
            });
            add("WrongKeyRefused", "A release signed with another key is refused", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, new TestMinisignKey(), "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                }, "mux trusts only key", ct).ConfigureAwait(false);
            });
            add("TamperedSumsRefused", "A SHA256SUMS changed after signing (to match a swapped archive) is refused", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                    byte[] evil = UpdateTestSupport.TarGz("evil");
                    string asset = RuntimeIds.ArchiveName("3.1.0", UpdateTestSupport.UnixRid);
                    feed.Put("3.1.0", asset, evil);
                    feed.Put("3.1.0", UpdateTrust.ChecksumAssetName, Encoding.UTF8.GetBytes(UpdateTestSupport.SumLine(asset, evil)));
                }, "does not match", ct).ConfigureAwait(false);
            });
            add("ArchiveMismatchRefused", "An archive that does not match its signed hash is refused and deleted", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                    feed.Put("3.1.0", RuntimeIds.ArchiveName("3.1.0", UpdateTestSupport.UnixRid), UpdateTestSupport.TarGz("swapped"));
                }, "Checksum mismatch", ct).ConfigureAwait(false);
            });
            add("NoEntryForRidRefused", "A signed list with no archive for this machine is refused", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, key, "3.1.0", "linux-arm64", UpdateTestSupport.TarGz("new"));
                }, "no entry for mux-3.1.0-linux-x64.tar.gz", ct).ConfigureAwait(false);
            });
            add("CorruptArchiveRefused", "A signed archive that is not a .tar.gz is refused", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.Zip("not a tar"));
                }, "Could not unpack", ct).ConfigureAwait(false);
            });
            add("ArchiveWithoutMuxRefused", "A signed archive with no mux at its top level is refused", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz(null, new Dictionary<string, string> { { "bin/mux", "nested" } }));
                }, "has no mux at its top level", ct).ConfigureAwait(false);
            });
            add("MissingArchiveRefused", "A release whose archive is listed but missing fails as a feed error", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateFeedException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                    feed.Remove("3.1.0", RuntimeIds.ArchiveName("3.1.0", UpdateTestSupport.UnixRid));
                }, "404", ct).ConfigureAwait(false);
            });
            add("MissingSumsRefused", "A release with no SHA256SUMS fails as a feed error", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateFeedException>((feed, key) =>
                {
                    feed.Put("3.1.0", RuntimeIds.ArchiveName("3.1.0", UpdateTestSupport.UnixRid), UpdateTestSupport.TarGz("new"));
                }, "SHA256SUMS", ct).ConfigureAwait(false);
            });
            add("NotSelfUpdating", "A package-manager install refuses to replace itself", async (CancellationToken ct) =>
            {
                InstallInfo brew = InstallDetector.Detect(new InstallProbe { ProcessPath = "/opt/homebrew/Cellar/mux/3.0.0/bin/mux", HomeDirectory = "/x", GetEnvironment = n => null, PathExists = p => false });
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                using (UpdateService service = new UpdateService(UpdateTestSupport.Options(brew, "3.0.0", feed, new TestMinisignKey().PublicKey)))
                {
                    InvalidOperationException ex = await MuxAssert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(null, ct), "refused").ConfigureAwait(false);
                    MuxAssert.Contains("homebrew", ex.Message, "names the method");
                    MuxAssert.AreEqual(0, feed.Requests.Count, "no network");
                }
            });
            add("BadVersionRefused", "A --version that is not a version is refused before any download", async (CancellationToken ct) =>
            {
                await WithUnixAsync(async (home, feed, key, install) =>
                {
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                    {
                        await MuxAssert.ThrowsAsync<ArgumentException>(() => service.InstallAsync("../../etc", ct), "traversal").ConfigureAwait(false);
                        await MuxAssert.ThrowsAsync<ArgumentException>(() => service.InstallAsync("latest-ish", ct), "word").ConfigureAwait(false);
                        MuxAssert.IsFalse((await service.InstallAsync("3.0.0", ct).ConfigureAwait(false)).Changed, "the running version is a no-op");
                    }

                    MuxAssert.AreEqual(0, feed.Requests.Count, "no network");
                }).ConfigureAwait(false);
            });
            add("RegularFileAtLinkRefused", "A regular file where the command link should be is never overwritten", async (CancellationToken ct) =>
            {
                await WithUnixAsync(async (home, feed, key, install) =>
                {
                    string link = Path.Combine(home, ".local", "bin", "mux");
                    File.Delete(link);
                    File.WriteAllText(link, "someone else's mux");
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                    {
                        await MuxAssert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync("3.1.0", ct), "refused").ConfigureAwait(false);
                    }

                    MuxAssert.AreEqual("someone else's mux", File.ReadAllText(link), "file untouched");
                    MuxAssert.AreEqual(0, feed.CountRequests("/download/"), "refused before downloading");
                    MuxAssert.IsFalse(Directory.Exists(Path.Combine(home, ".mux", "cli", "3.1.0")), "nothing unpacked");
                    MuxAssert.AreEqual("3.0.0", InstallRecord.TryLoad(Path.Combine(home, ".mux", "cli", "install.json"))!.Version, "record untouched");
                }).ConfigureAwait(false);
            });
            add("PathTraversalArchiveRefused", "An archive entry that escapes the folder is refused", async (CancellationToken ct) =>
            {
                await RefusedAsync<UpdateVerificationException>((feed, key) =>
                {
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new", new Dictionary<string, string> { { "../../escaped.txt", "x" } }));
                }, "Could not unpack", ct).ConfigureAwait(false);
            });
            add("EndToEndWindowsLayout", "A Windows-layout install swaps its files in place, keeps install.json, and moves aside removed files", async (CancellationToken ct) =>
            {
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    using (ReleaseFeedServer feed = new ReleaseFeedServer())
                    {
                        TestMinisignKey key = new TestMinisignKey();
                        string folder = Path.Combine(temp, "mux-cli");
                        InstallInfo install = UpdateTestSupport.WindowsInstall(folder, "3.0.0", feed.BaseUrl);
                        feed.Latest = "3.1.0";
                        UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.WindowsRid, UpdateTestSupport.Zip("new 3.1.0", new Dictionary<string, string> { { "new.dll", "added" } }));
                        using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                        {
                            UpdateInstallResult result = await service.InstallAsync(null, ct).ConfigureAwait(false);
                            MuxAssert.IsTrue(result.ExecutablePath.EndsWith(Path.Combine("mux-cli", "mux.exe"), StringComparison.Ordinal), "same exe path: " + result.ExecutablePath);
                        }

                        MuxAssert.AreEqual("new 3.1.0", File.ReadAllText(Path.Combine(folder, "mux.exe")), "exe replaced");
                        MuxAssert.AreEqual("added", File.ReadAllText(Path.Combine(folder, "new.dll")), "new file");
                        MuxAssert.IsFalse(File.Exists(Path.Combine(folder, "gone.dll")), "removed file gone");
                        InstallRecord record = InstallRecord.TryLoad(Path.Combine(folder, "install.json"))!;
                        MuxAssert.AreEqual("3.1.0", record.Version, "record kept and updated");
                        MuxAssert.AreEqual(folder, record.VersionDir, "version folder is the install folder");
                        MuxAssert.AreEqual("install.json,mux.exe,new.dll", string.Join(",", UpdateTestSupport.Names(folder)), "nothing else left");
                    }
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
        }

        #endregion

        #region Private-Methods

        private static async Task WithUnixAsync(Func<string, ReleaseFeedServer, TestMinisignKey, InstallInfo, Task> body)
        {
            if (OperatingSystem.IsWindows()) return;
            string home = UpdateTestSupport.TempFolder();
            try
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    TestMinisignKey key = new TestMinisignKey();
                    InstallInfo install = UpdateTestSupport.UnixInstall(home, "3.0.0", feed.BaseUrl);
                    await body(home, feed, key, install).ConfigureAwait(false);
                }
            }
            finally
            {
                UpdateTestSupport.Cleanup(home);
            }
        }

        private static async Task RefusedAsync<TException>(Action<ReleaseFeedServer, TestMinisignKey> publish, string messagePart, CancellationToken ct)
            where TException : Exception
        {
            await WithUnixAsync(async (home, feed, key, install) =>
            {
                feed.Latest = "3.1.0";
                publish(feed, key);
                using (UpdateService service = new UpdateService(UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey)))
                {
                    TException ex = await MuxAssert.ThrowsAsync<TException>(() => service.InstallAsync(null, ct), "refused").ConfigureAwait(false);
                    MuxAssert.Contains(messagePart, ex.Message, "message");
                }

                string root = Path.Combine(home, ".mux", "cli");
                string link = Path.Combine(home, ".local", "bin", "mux");
                MuxAssert.AreEqual(Path.Combine(root, "3.0.0", "mux"), new FileInfo(link).LinkTarget, "link untouched");
                MuxAssert.AreEqual("3.0.0", InstallRecord.TryLoad(Path.Combine(root, "install.json"))!.Version, "record untouched");
                MuxAssert.AreEqual("3.0.0,install.json", string.Join(",", UpdateTestSupport.Names(root)), "nothing new or left over");
            }).ConfigureAwait(false);
        }

        #endregion
    }
}
