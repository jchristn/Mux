namespace Mux.Core.Setup
{
    using System;
    using System.IO;

    /// <summary>
    /// Works out how the running mux was installed. A one-line install is recognized by its <c>install.json</c>
    /// record together with the executable living under the recorded folder, so a stray record never makes a
    /// package-manager install replace itself. Other installs are recognized by where the executable lives.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class InstallDetector
    {
        #region Public-Methods

        /// <summary>
        /// Detect the install for the running process.
        /// </summary>
        /// <returns>The install. Never null.</returns>
        public static InstallInfo DetectCurrent()
        {
            return Detect(InstallProbe.Current());
        }

        /// <summary>
        /// Detect the install described by a probe.
        /// </summary>
        /// <param name="probe">What to look at. Required.</param>
        /// <returns>The install. Never null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="probe"/> is null.</exception>
        public static InstallInfo Detect(InstallProbe probe)
        {
            ArgumentNullException.ThrowIfNull(probe);
            string exe = ResolveLinks(probe.ProcessPath);
            InstallInfo info = new InstallInfo { ExecutablePath = exe, IsWindows = probe.IsWindows };
            if (exe.Length == 0) return info;

            if (TryInstallScript(probe, exe, info)) return info;

            // Judge the location by the path as launched first, then with links resolved (a Homebrew prefix or a
            // package folder can itself be a link, as /home is on macOS).
            info.Method = ByLocation(probe, probe.ProcessPath);
            if (info.Method == InstallMethodEnum.Unknown) info.Method = ByLocation(probe, exe);
            return info;
        }

        /// <summary>
        /// The folder the one-line installer unpacks versions under on macOS and Linux: <c>MUX_INSTALL_ROOT</c>, or
        /// <c>~/.mux/cli</c>.
        /// </summary>
        /// <param name="probe">What to look at. Required.</param>
        /// <returns>The folder. Never null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="probe"/> is null.</exception>
        public static string UnixInstallRoot(InstallProbe probe)
        {
            ArgumentNullException.ThrowIfNull(probe);
            string? root = probe.GetEnvironment("MUX_INSTALL_ROOT");
            return string.IsNullOrWhiteSpace(root) ? Path.Combine(probe.HomeDirectory, ".mux", "cli") : root.Trim();
        }

        #endregion

        #region Private-Methods

        private static bool TryInstallScript(InstallProbe probe, string exe, InstallInfo info)
        {
            string root = probe.IsWindows ? (Path.GetDirectoryName(exe) ?? string.Empty) : UnixInstallRoot(probe);
            if (root.Length == 0) return false;
            string recordPath = Path.Combine(root, InstallRecord.FileName);
            InstallRecord? record = InstallRecord.TryLoad(recordPath);
            if (record == null || !record.IsInstallScript) return false;
            if (!IsUnder(exe, root, probe.IsWindows)) return false;

            info.Method = InstallMethodEnum.InstallScript;
            info.Record = record;
            info.RecordPath = recordPath;
            info.InstallRoot = root;
            return true;
        }

        private static InstallMethodEnum ByLocation(InstallProbe probe, string exe)
        {
            string name = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            string p = exe.Replace('\\', '/').ToLowerInvariant();
            if (name == "dotnet") return InstallMethodEnum.Development;
            if (p.Contains("/.dotnet/tools/", StringComparison.Ordinal)) return InstallMethodEnum.DotnetTool;
            if (probe.IsWindows)
            {
                if (p.Contains("/scoop/apps/", StringComparison.Ordinal)) return InstallMethodEnum.Scoop;
                if (p.Contains("/chocolatey/", StringComparison.Ordinal)) return InstallMethodEnum.Chocolatey;
                if (p.Contains("/program files/mux/", StringComparison.Ordinal) || p.Contains("/programs/mux/", StringComparison.Ordinal) || p.Contains("/winget/packages/", StringComparison.Ordinal)) return InstallMethodEnum.WindowsInstaller;
                return InstallMethodEnum.Unknown;
            }

            if (p.Contains("/cellar/", StringComparison.Ordinal) || p.StartsWith("/opt/homebrew/", StringComparison.Ordinal) || p.StartsWith("/home/linuxbrew/", StringComparison.Ordinal)) return InstallMethodEnum.Homebrew;
            if (p.Contains(".app/contents/macos/", StringComparison.Ordinal))
            {
                bool cask = probe.PathExists("/opt/homebrew/Caskroom/mux") || probe.PathExists("/usr/local/Caskroom/mux");
                return cask ? InstallMethodEnum.HomebrewCask : InstallMethodEnum.MacApp;
            }

            if (!string.IsNullOrEmpty(probe.GetEnvironment("APPIMAGE"))) return InstallMethodEnum.AppImage;
            if (p.StartsWith("/opt/mux/", StringComparison.Ordinal) || p.StartsWith("/usr/lib/mux/", StringComparison.Ordinal) || p == "/usr/bin/mux")
            {
                if (probe.PathExists("/var/lib/dpkg/info/mux.list")) return InstallMethodEnum.Apt;
                if (probe.PathExists("/usr/bin/dnf") || probe.PathExists("/usr/bin/rpm")) return InstallMethodEnum.Dnf;
            }

            return InstallMethodEnum.Unknown;
        }

        private static bool IsUnder(string path, string folder, bool windows)
        {
            StringComparison comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            string full = RealPath(path);
            string root = RealPath(folder).TrimEnd('/') + "/";
            return full.StartsWith(root, comparison);
        }

        private static string ResolveLinks(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            return RealPath(path);
        }

        // The path with every symlinked component replaced by its target (like realpath), using forward slashes on
        // every platform. Missing components are kept as they are.
        private static string RealPath(string path)
        {
            string current;
            try
            {
                current = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return path.Replace('\\', '/');
            }

            for (int hops = 0; hops < 40; hops++)
            {
                string? changed = ResolveFirstLink(current);
                if (changed == null) break;
                current = changed;
            }

            return current.Replace('\\', '/');
        }

        private static string? ResolveFirstLink(string fullPath)
        {
            string? root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrEmpty(root)) return null;
            string[] parts = fullPath.Substring(root.Length).Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            string built = root;
            for (int i = 0; i < parts.Length; i++)
            {
                built = Path.Combine(built, parts[i]);
                try
                {
                    FileSystemInfo info = Directory.Exists(built) ? new DirectoryInfo(built) : new FileInfo(built);
                    if (!info.Exists || info.LinkTarget == null) continue;
                    string target = info.LinkTarget;
                    string parent = Path.GetDirectoryName(built) ?? root;
                    string resolved = Path.GetFullPath(Path.IsPathRooted(target) ? target : Path.Combine(parent, target));
                    for (int j = i + 1; j < parts.Length; j++) resolved = Path.Combine(resolved, parts[j]);
                    return resolved;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                {
                    return null;
                }
            }

            return null;
        }

        #endregion
    }
}
