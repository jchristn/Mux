namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Mux.Core.Setup;

    /// <summary>
    /// Install detection: one-line installs by record and location, every package manager and installer by where the
    /// executable lives, and the update command shown for each.
    /// </summary>
    public static class UpdateDetectionCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("ScriptInstallUnix", "A one-line install on macOS or Linux is found through the command link and its record", () =>
            {
                string home = UpdateTestSupport.TempFolder();
                try
                {
                    InstallInfo info = UpdateTestSupport.UnixInstall(home, "3.0.0", "http://127.0.0.1:1/releases");
                    MuxAssert.AreEqual(InstallMethodEnum.InstallScript, info.Method, "method");
                    MuxAssert.IsTrue(info.CanSelfUpdate, "self-updates");
                    MuxAssert.AreEqual("3.0.0", info.Record!.Version, "record version");
                    MuxAssert.IsTrue(info.ExecutablePath.EndsWith("/3.0.0/mux", StringComparison.Ordinal), "link resolved to the version folder: " + info.ExecutablePath);
                    MuxAssert.AreEqual("mux update", info.UpdateCommand, "command");
                    MuxAssert.AreEqual("install-script", info.MethodName, "name");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(home);
                }
            });
            add("ScriptInstallRootOverride", "MUX_INSTALL_ROOT moves where the record is looked for", () =>
            {
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    string root = Path.Combine(temp, "custom");
                    Directory.CreateDirectory(Path.Combine(root, "3.0.0"));
                    File.WriteAllText(Path.Combine(root, "3.0.0", "mux"), "x");
                    new InstallRecord { Method = "install-script", Version = "3.0.0" }.Save(Path.Combine(root, "install.json"));
                    InstallProbe probe = new InstallProbe { ProcessPath = Path.Combine(root, "3.0.0", "mux"), HomeDirectory = temp, GetEnvironment = n => n == "MUX_INSTALL_ROOT" ? root : null };
                    MuxAssert.AreEqual(InstallMethodEnum.InstallScript, InstallDetector.Detect(probe).Method, "found under the override");
                    probe.GetEnvironment = n => null;
                    MuxAssert.AreEqual(InstallMethodEnum.Unknown, InstallDetector.Detect(probe).Method, "not found under ~/.mux/cli");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
            add("StrayRecordIgnored", "A record never makes an executable elsewhere self-update", () =>
            {
                string home = UpdateTestSupport.TempFolder();
                try
                {
                    UpdateTestSupport.UnixInstall(home, "3.0.0", "http://127.0.0.1:1/releases");
                    InstallProbe probe = new InstallProbe { ProcessPath = "/opt/homebrew/Cellar/mux/3.0.0/bin/mux", HomeDirectory = home, GetEnvironment = n => null, PathExists = p => false };
                    InstallInfo info = InstallDetector.Detect(probe);
                    MuxAssert.AreEqual(InstallMethodEnum.Homebrew, info.Method, "location wins");
                    MuxAssert.IsFalse(info.CanSelfUpdate, "no self-update");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(home);
                }
            });
            add("OtherMethodRecordIgnored", "A record with another method, or a corrupt record, is not a one-line install", () =>
            {
                string home = UpdateTestSupport.TempFolder();
                try
                {
                    string root = Path.Combine(home, ".mux", "cli");
                    Directory.CreateDirectory(Path.Combine(root, "3.0.0"));
                    File.WriteAllText(Path.Combine(root, "3.0.0", "mux"), "x");
                    InstallProbe probe = new InstallProbe { ProcessPath = Path.Combine(root, "3.0.0", "mux"), HomeDirectory = home, GetEnvironment = n => null };
                    new InstallRecord { Method = "manual" }.Save(Path.Combine(root, "install.json"));
                    MuxAssert.AreEqual(InstallMethodEnum.Unknown, InstallDetector.Detect(probe).Method, "other method");
                    File.WriteAllText(Path.Combine(root, "install.json"), "{ not json");
                    MuxAssert.AreEqual(InstallMethodEnum.Unknown, InstallDetector.Detect(probe).Method, "corrupt");
                    MuxAssert.IsNull(InstallRecord.TryLoad(Path.Combine(root, "install.json")), "corrupt record reads as null");
                    MuxAssert.IsNull(InstallRecord.TryLoad(Path.Combine(root, "missing.json")), "missing record reads as null");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(home);
                }
            });
            add("ScriptInstallWindows", "A one-line install on Windows is found by install.json next to mux.exe", () =>
            {
                string folder = UpdateTestSupport.TempFolder();
                try
                {
                    InstallInfo info = UpdateTestSupport.WindowsInstall(Path.Combine(folder, "mux-cli"), "3.0.0", "http://127.0.0.1:1/releases");
                    MuxAssert.AreEqual(InstallMethodEnum.InstallScript, info.Method, "method");
                    MuxAssert.IsTrue(info.IsWindows, "windows");
                    MuxAssert.IsTrue(info.CanSelfUpdate, "self-updates");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(folder);
                }
            });
            add("PackageManagersByLocation", "Package managers and installers are recognized by location and never self-update", () =>
            {
                List<string[]> cases = new List<string[]>
                {
                    new[] { "unix", "/opt/homebrew/Cellar/mux/3.0.0/bin/mux", "Homebrew", "brew upgrade mux" },
                    new[] { "unix", "/usr/local/Cellar/mux/3.0.0/bin/mux", "Homebrew", "brew upgrade mux" },
                    new[] { "unix", "/home/linuxbrew/.linuxbrew/bin/mux", "Homebrew", "brew upgrade mux" },
                    new[] { "unix", "/Applications/mux.app/Contents/MacOS/mux", "MacApp", "" },
                    new[] { "unix", "/home/u/.dotnet/tools/mux", "DotnetTool", "dotnet tool update -g Mux.Cli" },
                    new[] { "unix", "/usr/share/dotnet/dotnet", "Development", "" },
                    new[] { "unix", "/home/u/Downloads/mux-3.0.0/mux", "Unknown", "" },
                    new[] { "win", "C:\\Users\\u\\scoop\\apps\\mux\\current\\mux.exe", "Scoop", "scoop update mux" },
                    new[] { "win", "C:\\ProgramData\\chocolatey\\lib\\mux\\tools\\mux.exe", "Chocolatey", "choco upgrade mux" },
                    new[] { "win", "C:\\Program Files\\mux\\mux.exe", "WindowsInstaller", "winget upgrade jchristn.mux" },
                    new[] { "win", "C:\\Users\\u\\AppData\\Local\\Programs\\mux\\mux.exe", "WindowsInstaller", "winget upgrade jchristn.mux" },
                    new[] { "win", "C:\\Users\\u\\AppData\\Local\\Microsoft\\WinGet\\Packages\\jchristn.mux\\mux.exe", "WindowsInstaller", "winget upgrade jchristn.mux" },
                    new[] { "win", "C:\\Users\\u\\.dotnet\\tools\\mux.exe", "DotnetTool", "dotnet tool update -g Mux.Cli" },
                    new[] { "win", "D:\\tools\\mux\\mux.exe", "Unknown", "" }
                };
                foreach (string[] c in cases)
                {
                    InstallProbe probe = new InstallProbe { ProcessPath = c[1], IsWindows = c[0] == "win", HomeDirectory = "/nonexistent-home", GetEnvironment = n => null, PathExists = p => false };
                    InstallInfo info = InstallDetector.Detect(probe);
                    MuxAssert.AreEqual(c[2], info.Method.ToString(), c[1]);
                    MuxAssert.AreEqual(c[3], info.UpdateCommand ?? string.Empty, c[1] + " command");
                    MuxAssert.IsFalse(info.CanSelfUpdate, c[1] + " does not self-update");
                }
            });
            add("PackageManagersByMarker", "Casks, apt, dnf, and AppImages are told apart by marker files and the environment", () =>
            {
                InstallInfo cask = InstallDetector.Detect(new InstallProbe { ProcessPath = "/Applications/mux.app/Contents/MacOS/mux", HomeDirectory = "/x", GetEnvironment = n => null, PathExists = p => p == "/opt/homebrew/Caskroom/mux" });
                MuxAssert.AreEqual(InstallMethodEnum.HomebrewCask, cask.Method, "cask");
                MuxAssert.AreEqual("brew upgrade --cask mux", cask.UpdateCommand, "cask command");
                InstallInfo apt = InstallDetector.Detect(new InstallProbe { ProcessPath = "/opt/mux/mux", HomeDirectory = "/x", GetEnvironment = n => null, PathExists = p => p == "/var/lib/dpkg/info/mux.list" });
                MuxAssert.AreEqual(InstallMethodEnum.Apt, apt.Method, "apt");
                MuxAssert.Contains("apt install --only-upgrade mux", apt.UpdateCommand, "apt command");
                InstallInfo dnf = InstallDetector.Detect(new InstallProbe { ProcessPath = "/opt/mux/mux", HomeDirectory = "/x", GetEnvironment = n => null, PathExists = p => p == "/usr/bin/dnf" });
                MuxAssert.AreEqual(InstallMethodEnum.Dnf, dnf.Method, "dnf");
                MuxAssert.AreEqual("sudo dnf upgrade mux", dnf.UpdateCommand, "dnf command");
                InstallInfo bare = InstallDetector.Detect(new InstallProbe { ProcessPath = "/opt/mux/mux", HomeDirectory = "/x", GetEnvironment = n => null, PathExists = p => false });
                MuxAssert.AreEqual(InstallMethodEnum.Unknown, bare.Method, "unpacked to /opt/mux by hand");
                InstallInfo appImage = InstallDetector.Detect(new InstallProbe { ProcessPath = "/tmp/.mount_muxAbc/usr/bin/mux", HomeDirectory = "/x", GetEnvironment = n => n == "APPIMAGE" ? "/home/u/mux.AppImage" : null, PathExists = p => false });
                MuxAssert.AreEqual(InstallMethodEnum.AppImage, appImage.Method, "appimage");
                MuxAssert.IsNull(appImage.UpdateCommand, "appimage is a download");
            });
            add("EmptyProcessPath", "An unknown executable path is an unknown install", () =>
            {
                InstallInfo info = InstallDetector.Detect(new InstallProbe { ProcessPath = "", HomeDirectory = "/x", GetEnvironment = n => null });
                MuxAssert.AreEqual(InstallMethodEnum.Unknown, info.Method, "unknown");
                MuxAssert.AreEqual("unknown", info.MethodName, "name");
            });
            add("MethodNamesStable", "Every install method has a distinct stable name", () =>
            {
                HashSet<string> names = new HashSet<string>();
                foreach (InstallMethodEnum method in Enum.GetValues<InstallMethodEnum>())
                {
                    string name = InstallCommands.Name(method);
                    MuxAssert.IsTrue(names.Add(name), "unique: " + name);
                    MuxAssert.AreEqual(name.ToLowerInvariant(), name, "lower-case: " + name);
                }
            });
            add("CurrentProcessDetects", "Detecting the running test process does not throw and is never a one-line install", () =>
            {
                InstallInfo info = InstallDetector.DetectCurrent();
                MuxAssert.IsFalse(info.CanSelfUpdate, "test host does not self-update");
            });
        }

        #endregion
    }
}
