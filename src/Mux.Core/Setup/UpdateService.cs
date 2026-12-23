namespace Mux.Core.Setup
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Http;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Checks for and installs new releases of the <c>mux</c> command. An install is trusted only when the release's
    /// <c>SHA256SUMS</c> carries a minisign signature from <see cref="UpdateServiceOptions.TrustedKey"/> and the
    /// archive's SHA-256 matches its signed entry; only then is it unpacked to <c>~/.mux/cli/&lt;version&gt;</c> and the
    /// command link switched (or, on Windows, the install folder's files swapped). Only installs the one-line
    /// installer made are replaced.
    /// <para>Thread safety: safe to call concurrently for checks; run one install at a time.</para>
    /// </summary>
    public class UpdateService : IDisposable
    {
        #region Public-Members

        /// <summary>The largest <c>SHA256SUMS</c> accepted: 1 MiB.</summary>
        public const long MaxChecksumBytes = 1024 * 1024;

        /// <summary>The largest signature file accepted: 16 KiB.</summary>
        public const long MaxSignatureBytes = 16 * 1024;

        /// <summary>The largest archive accepted: 1 GiB.</summary>
        public const long MaxArchiveBytes = 1024L * 1024 * 1024;

        /// <summary>The release base URL in use. Never null.</summary>
        public string BaseUrl
        {
            get => _Feed.BaseUrl;
        }

        #endregion

        #region Private-Members

        private readonly UpdateServiceOptions _Options;
        private readonly HttpClient _Client;
        private readonly ReleaseFeed _Feed;
        private bool _Disposed = false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="options">What to work with. Required.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        public UpdateService(UpdateServiceOptions options)
        {
            _Options = options ?? throw new ArgumentNullException(nameof(options));
            HttpMessageHandler handler = options.Handler ?? new HttpClientHandler { AllowAutoRedirect = true };
            _Client = new HttpClient(handler, options.Handler == null) { Timeout = options.DownloadTimeout };
            _Client.DefaultRequestHeaders.UserAgent.ParseAdd("mux-update/" + SafeVersion(options.CurrentVersion));
            _Feed = new ReleaseFeed(_Client, ResolveBaseUrl(options));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Find the latest release and compare it with the running version. Never throws for network or feed problems:
        /// they are reported in <see cref="UpdateCheckResult.Error"/>.
        /// </summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>The result. Never null.</returns>
        /// <exception cref="OperationCanceledException">Canceled by <paramref name="token"/>.</exception>
        public async Task<UpdateCheckResult> CheckAsync(CancellationToken token)
        {
            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                limit.CancelAfter(_Options.CheckTimeout);
                try
                {
                    string latest = await _Feed.ResolveLatestVersionAsync(limit.Token).ConfigureAwait(false);
                    return UpdateCheckResult.For(_Options.Install, _Options.CurrentVersion, latest, DateTime.UtcNow, _Feed.ReleasePageUrl(latest));
                }
                catch (UpdateFeedException ex)
                {
                    return Failed(ex.Message);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    return Failed("The update check timed out after " + (int)_Options.CheckTimeout.TotalSeconds + " seconds.");
                }
            }
        }

        /// <summary>
        /// Install a release: the latest when <paramref name="version"/> is null, otherwise that version (which may
        /// be older, to roll back). With no version and nothing newer, nothing changes.
        /// </summary>
        /// <param name="version">The version to install, or null for the latest.</param>
        /// <param name="token">Cancellation.</param>
        /// <returns>What happened. Never null.</returns>
        /// <exception cref="InvalidOperationException">This install does not update itself (see <see cref="InstallInfo.UpdateCommand"/>).</exception>
        /// <exception cref="ArgumentException"><paramref name="version"/> is not a version.</exception>
        /// <exception cref="UpdateFeedException">The release cannot be downloaded.</exception>
        /// <exception cref="UpdateVerificationException">The release is unsigned, wrongly signed, or does not match its checksum.</exception>
        /// <exception cref="OperationCanceledException">Canceled by <paramref name="token"/>.</exception>
        public async Task<UpdateInstallResult> InstallAsync(string? version, CancellationToken token)
        {
            InstallInfo install = _Options.Install;
            if (!install.CanSelfUpdate || install.Record == null)
            {
                throw new InvalidOperationException("This mux was not installed by the one-line installer (it is a " + install.MethodName + " install), so it does not replace itself.");
            }

            string target;
            if (string.IsNullOrWhiteSpace(version))
            {
                target = await _Feed.ResolveLatestVersionAsync(token).ConfigureAwait(false);
                ReleaseVersion latest = ReleaseVersion.Parse(target);
                if (!latest.IsNewerThan(ParseOrNull(_Options.CurrentVersion))) return Unchanged();
            }
            else
            {
                if (!ReleaseVersion.TryParse(version, out ReleaseVersion? requested) || requested == null) throw new ArgumentException("'" + version + "' is not a version (expected something like 3.1.0).", nameof(version));
                target = requested.ToString();
                if (requested.CompareTo(ParseOrNull(_Options.CurrentVersion)) == 0) return Unchanged();
            }

            return await InstallVersionAsync(install, install.Record, target, token).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            _Client.Dispose();
            GC.SuppressFinalize(this);
        }

        #endregion

        #region Private-Methods

        private async Task<UpdateInstallResult> InstallVersionAsync(InstallInfo install, InstallRecord record, string target, CancellationToken token)
        {
            if (!install.IsWindows) CommandLinkSwitcher.EnsureReplaceable(Path.Combine(CommandFolder(record, install.InstallRoot), "mux"));
            string rid = !string.IsNullOrWhiteSpace(_Options.Rid) ? _Options.Rid.Trim() : !string.IsNullOrWhiteSpace(record.Rid) ? record.Rid : RuntimeIds.Current();
            string asset = RuntimeIds.ArchiveName(target, rid);
            ChecksumManifest sums = await DownloadVerifiedSumsAsync(target, token).ConfigureAwait(false);
            if (!sums.TryGet(asset, out string? expected) || expected == null)
            {
                throw new UpdateVerificationException("The signed SHA256SUMS for " + target + " has no entry for " + asset + "; mux " + target + " may not publish " + rid + ".");
            }

            string root = install.InstallRoot;
            Directory.CreateDirectory(root);
            string id = Guid.NewGuid().ToString("N");
            string download = Path.Combine(root, ".download-" + id + (asset.EndsWith(".zip", StringComparison.Ordinal) ? ".zip" : ".tar.gz"));
            string staging = Path.Combine(root, ".staging-" + target + "-" + id);
            try
            {
                string? actual;
                using (FileStream file = new FileStream(download, FileMode.CreateNew, FileAccess.Write))
                {
                    actual = await _Feed.TryDownloadToAsync(target, asset, file, MaxArchiveBytes, token).ConfigureAwait(false);
                }

                if (actual == null) throw new UpdateFeedException("Release " + target + " lists " + asset + " but it cannot be downloaded (HTTP 404).");
                if (!string.Equals(actual, expected, StringComparison.Ordinal))
                {
                    throw new UpdateVerificationException("Checksum mismatch for " + asset + " (expected " + expected + ", got " + actual + "). The download is corrupt or was tampered with; nothing was installed.");
                }

                ArchiveExtractor.Extract(download, staging);
                string exeName = install.IsWindows ? "mux.exe" : "mux";
                if (!File.Exists(Path.Combine(staging, exeName))) throw new UpdateVerificationException(asset + " has no " + exeName + " at its top level.");
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Path.Combine(staging, exeName), (UnixFileMode)0x1ED);

                string executable = install.IsWindows ? SwapWindows(staging, root, exeName, download) : SwitchUnix(record, staging, root, target, exeName);
                string previous = _Options.CurrentVersion;
                record.Version = target;
                record.Rid = rid;
                record.VersionDir = install.IsWindows ? (string.IsNullOrWhiteSpace(record.VersionDir) ? root : record.VersionDir) : Path.GetDirectoryName(executable) ?? root;
                record.BaseUrl = _Feed.BaseUrl;
                record.Save(install.RecordPath);
                return new UpdateInstallResult
                {
                    PreviousVersion = previous,
                    Version = target,
                    Changed = true,
                    ExecutablePath = executable,
                    ArchiveSha256 = actual,
                    SignedByKeyId = _Options.TrustedKey.KeyIdHex
                };
            }
            finally
            {
                TryDelete(download);
                TryDelete(staging);
            }
        }

        private async Task<ChecksumManifest> DownloadVerifiedSumsAsync(string target, CancellationToken token)
        {
            byte[]? sums = await _Feed.TryDownloadAsync(target, UpdateTrust.ChecksumAssetName, MaxChecksumBytes, token).ConfigureAwait(false);
            if (sums == null) throw new UpdateFeedException("Release " + target + " has no " + UpdateTrust.ChecksumAssetName + ".");
            byte[]? signature = await _Feed.TryDownloadAsync(target, UpdateTrust.SignatureAssetName, MaxSignatureBytes, token).ConfigureAwait(false);
            if (signature == null) throw new UpdateVerificationException("Release " + target + " is not signed (it has no " + UpdateTrust.SignatureAssetName + "); mux installs only signed releases.");

            MinisignVerifier.Verify(sums, MinisignSignature.Parse(Encoding.UTF8.GetString(signature)), _Options.TrustedKey);
            return ChecksumManifest.Parse(Encoding.UTF8.GetString(sums));
        }

        private static string SwitchUnix(InstallRecord record, string staging, string root, string target, string exeName)
        {
            string versionDir = Path.Combine(root, target);
            string? previousDir = string.IsNullOrWhiteSpace(record.VersionDir) ? null : Path.GetFullPath(record.VersionDir);
            if (Directory.Exists(versionDir)) Directory.Delete(versionDir, true);
            Directory.Move(staging, versionDir);
            string executable = Path.Combine(versionDir, exeName);
            CommandLinkSwitcher.Switch(Path.Combine(CommandFolder(record, root), "mux"), executable);
            PruneVersions(root, versionDir, previousDir);
            return executable;
        }

        private static string CommandFolder(InstallRecord record, string root)
        {
            return string.IsNullOrWhiteSpace(record.BinDir) ? root : record.BinDir;
        }

        private static string SwapWindows(string staging, string root, string exeName, string download)
        {
            WindowsFileSwap.Apply(staging, root, new List<string> { InstallRecord.FileName, Path.GetFileName(download), Path.GetFileName(staging) });
            return Path.Combine(root, exeName);
        }

        private static void PruneVersions(string root, string keep, string? previous)
        {
            foreach (string folder in Directory.EnumerateDirectories(root))
            {
                string full = Path.GetFullPath(folder);
                if (string.Equals(full, Path.GetFullPath(keep), StringComparison.Ordinal)) continue;
                if (previous != null && string.Equals(full, previous, StringComparison.Ordinal)) continue;
                if (Path.GetFileName(full).StartsWith(".staging-", StringComparison.Ordinal) || char.IsAsciiDigit(Path.GetFileName(full)[0])) TryDelete(full);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
                else if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Left for the next update to clean up.
            }
        }

        private UpdateCheckResult Failed(string message)
        {
            UpdateCheckResult result = UpdateCheckResult.For(_Options.Install, _Options.CurrentVersion, null, null, null);
            result.Error = message;
            return result;
        }

        private UpdateInstallResult Unchanged()
        {
            return new UpdateInstallResult { PreviousVersion = _Options.CurrentVersion, Version = _Options.CurrentVersion, Changed = false };
        }

        private static ReleaseVersion? ParseOrNull(string? text)
        {
            return ReleaseVersion.TryParse(text, out ReleaseVersion? version) ? version : null;
        }

        private static string SafeVersion(string? version)
        {
            return ReleaseVersion.TryParse(version, out ReleaseVersion? parsed) && parsed != null ? parsed.ToString() : "0.0.0";
        }

        private static string? ResolveBaseUrl(UpdateServiceOptions options)
        {
            if (!string.IsNullOrWhiteSpace(options.BaseUrl)) return options.BaseUrl;
            string? env = options.GetEnvironment("MUX_UPDATE_BASE_URL");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            string? recorded = options.Install.Record?.BaseUrl;
            return string.IsNullOrWhiteSpace(recorded) ? null : recorded;
        }

        #endregion
    }
}
