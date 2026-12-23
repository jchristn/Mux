namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Mux.Core.Setup;

    /// <summary>
    /// The Windows in-place file swap and the macOS and Linux command link switch, unit by unit.
    /// </summary>
    public static class UpdateSwapCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("SwapReplacesAndMovesAside", "The swap moves new files in, moves replaced and removed ones aside, and keeps named files", () =>
            {
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    string install = Path.Combine(temp, "install");
                    string staging = Path.Combine(temp, "staging");
                    Directory.CreateDirectory(install);
                    Directory.CreateDirectory(Path.Combine(staging, "runtimes"));
                    File.WriteAllText(Path.Combine(install, "mux.exe"), "old");
                    File.WriteAllText(Path.Combine(install, "removed.dll"), "old");
                    File.WriteAllText(Path.Combine(install, "install.json"), "{}");
                    Directory.CreateDirectory(Path.Combine(install, "runtimes"));
                    File.WriteAllText(Path.Combine(install, "runtimes", "old.so"), "old");
                    File.WriteAllText(Path.Combine(staging, "mux.exe"), "new");
                    File.WriteAllText(Path.Combine(staging, "runtimes", "new.so"), "new");

                    int movedAside = WindowsFileSwap.Apply(staging, install, new List<string> { "install.json" });
                    MuxAssert.AreEqual(3, movedAside, "mux.exe, removed.dll, and runtimes moved aside");
                    MuxAssert.AreEqual("new", File.ReadAllText(Path.Combine(install, "mux.exe")), "exe replaced");
                    MuxAssert.AreEqual("new", File.ReadAllText(Path.Combine(install, "runtimes", "new.so")), "folder replaced");
                    MuxAssert.IsFalse(File.Exists(Path.Combine(install, "runtimes", "old.so")), "old folder content gone");
                    MuxAssert.AreEqual("{}", File.ReadAllText(Path.Combine(install, "install.json")), "kept file untouched");
                    MuxAssert.AreEqual("install.json,mux.exe,runtimes", string.Join(",", UpdateTestSupport.Names(install)), "leftovers cleaned when not in use");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
            add("CleanupLeftovers", "Copies moved aside by an earlier update are deleted on the next run; other files stay", () =>
            {
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    File.WriteAllText(Path.Combine(temp, "mux.exe.old-abc"), "x");
                    Directory.CreateDirectory(Path.Combine(temp, "runtimes.old-abc"));
                    File.WriteAllText(Path.Combine(temp, "mux.exe"), "x");
                    MuxAssert.AreEqual(2, WindowsFileSwap.CleanupLeftovers(temp), "two removed");
                    MuxAssert.AreEqual("mux.exe", string.Join(",", UpdateTestSupport.Names(temp)), "the rest kept");
                    MuxAssert.AreEqual(0, WindowsFileSwap.CleanupLeftovers(Path.Combine(temp, "missing")), "missing folder is fine");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
            add("SwapSkipsStagingInside", "A staging folder inside the install folder is not moved aside or copied into itself", () =>
            {
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    string staging = Path.Combine(temp, ".staging-x");
                    Directory.CreateDirectory(staging);
                    File.WriteAllText(Path.Combine(staging, "mux.exe"), "new");
                    File.WriteAllText(Path.Combine(temp, "mux.exe"), "old");
                    WindowsFileSwap.Apply(staging, temp, new List<string>());
                    MuxAssert.AreEqual("new", File.ReadAllText(Path.Combine(temp, "mux.exe")), "replaced");
                    MuxAssert.IsTrue(Directory.Exists(staging), "staging left for the caller to delete");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
            add("LinkSwitch", "The command link switches atomically and an existing link is replaced", () =>
            {
                if (OperatingSystem.IsWindows()) return;
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    string a = Path.Combine(temp, "a");
                    string b = Path.Combine(temp, "b");
                    File.WriteAllText(a, "A");
                    File.WriteAllText(b, "B");
                    string link = Path.Combine(temp, "bin", "mux");
                    CommandLinkSwitcher.Switch(link, a);
                    MuxAssert.AreEqual("A", File.ReadAllText(link), "first");
                    CommandLinkSwitcher.Switch(link, b);
                    MuxAssert.AreEqual("B", File.ReadAllText(link), "switched");
                    MuxAssert.AreEqual("mux", string.Join(",", UpdateTestSupport.Names(Path.Combine(temp, "bin"))), "no temp links left");
                    File.Delete(link);
                    File.WriteAllText(link, "regular");
                    MuxAssert.Throws<InvalidOperationException>(() => CommandLinkSwitcher.Switch(link, a), "regular file refused");
                    MuxAssert.AreEqual("regular", File.ReadAllText(link), "untouched");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
            add("RecordRoundTrip", "install.json round-trips in the installers' field names", () =>
            {
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    string path = Path.Combine(temp, "install.json");
                    File.WriteAllText(path, "{\n  \"method\": \"install-script\",\n  \"version\": \"3.1.0\",\n  \"rid\": \"osx-arm64\",\n  \"binDir\": \"/b\",\n  \"versionDir\": \"/v\",\n  \"baseUrl\": \"https://example.invalid/releases\"\n}\n");
                    InstallRecord record = InstallRecord.TryLoad(path)!;
                    MuxAssert.IsTrue(record.IsInstallScript, "method");
                    MuxAssert.AreEqual("osx-arm64", record.Rid, "rid");
                    MuxAssert.AreEqual("/b", record.BinDir, "binDir");
                    record.Version = "3.2.0";
                    record.Save(path);
                    string text = File.ReadAllText(path);
                    foreach (string field in new[] { "\"method\"", "\"version\": \"3.2.0\"", "\"rid\"", "\"binDir\"", "\"versionDir\"", "\"baseUrl\"" }) MuxAssert.Contains(field, text, field);
                    MuxAssert.DoesNotContain("isInstallScript", text, "computed property not written");
                    MuxAssert.AreEqual("install.json", string.Join(",", UpdateTestSupport.Names(temp)), "no temp files left");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
        }

        #endregion
    }
}
