namespace Test.Shared.Suites.Update
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.Commands;
    using Mux.Core.Models;
    using Mux.Core.Setup;
    using Mux.Localization;

    /// <summary>
    /// <c>mux update</c> end to end against a feed on <c>127.0.0.1</c>, its usage errors, the start-up notice, and
    /// the verb's registration.
    /// </summary>
    public static class UpdateCommandCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            add("CommandUpdatesScriptInstall", "mux update on a one-line install checks, installs, verifies, and says so", async (CancellationToken ct) =>
            {
                await WithScriptInstallAsync(async (home, feed, key, context) =>
                {
                    feed.Latest = "3.1.0";
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                    StringWriter output = new StringWriter();
                    StringWriter error = new StringWriter();
                    int code = UpdateCommand.Run(Array.Empty<string>(), output, error, context);
                    MuxAssert.AreEqual(0, code, "exit code; stderr: " + error);
                    string text = output.ToString();
                    MuxAssert.Contains(Loc.T("cli.update.installed", "3.1.0", "3.0.0"), text, "installed line");
                    MuxAssert.Contains(key.PublicKey.KeyIdHex, text, "names the signing key");
                    MuxAssert.AreEqual("new", File.ReadAllText(Path.Combine(home, ".local", "bin", "mux")), "switched");
                    await Task.CompletedTask.ConfigureAwait(false);
                }).ConfigureAwait(false);
            });
            add("CommandCheckOnly", "mux update --check reports and changes nothing; --json prints the check", async (CancellationToken ct) =>
            {
                await WithScriptInstallAsync(async (home, feed, key, context) =>
                {
                    feed.Latest = "3.1.0";
                    UpdateTestSupport.Publish(feed, key, "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("new"));
                    StringWriter output = new StringWriter();
                    MuxAssert.AreEqual(0, UpdateCommand.Run(new[] { "--check" }, output, new StringWriter(), context), "exit");
                    MuxAssert.Contains("3.1.0", output.ToString(), "names the release");
                    MuxAssert.Contains(Loc.T("cli.update.runUpdate"), output.ToString(), "says how");
                    MuxAssert.AreEqual(0, feed.CountRequests("/download/"), "nothing downloaded");
                    MuxAssert.AreEqual("old 3.0.0", File.ReadAllText(Path.Combine(home, ".local", "bin", "mux")), "unchanged");

                    StringWriter jsonOut = new StringWriter();
                    MuxAssert.AreEqual(0, UpdateCommand.Run(new[] { "--check", "--json" }, jsonOut, new StringWriter(), context), "json exit");
                    using (JsonDocument doc = JsonDocument.Parse(jsonOut.ToString()))
                    {
                        MuxAssert.AreEqual("3.1.0", doc.RootElement.GetProperty("latestVersion").GetString(), "latestVersion");
                        MuxAssert.IsTrue(doc.RootElement.GetProperty("updateAvailable").GetBoolean(), "updateAvailable");
                        MuxAssert.AreEqual("install-script", doc.RootElement.GetProperty("installMethod").GetString(), "installMethod");
                        MuxAssert.IsTrue(doc.RootElement.GetProperty("canSelfUpdate").GetBoolean(), "canSelfUpdate");
                    }

                    MuxAssert.AreEqual("3.1.0", UpdateCheckRecord.Load(UpdateCheckRecord.PathIn(context.ConfigDirectory)).LatestVersion, "check shared with other surfaces");
                    await Task.CompletedTask.ConfigureAwait(false);
                }).ConfigureAwait(false);
            });
            add("CommandUpToDate", "mux update when current says so and exits 0", async (CancellationToken ct) =>
            {
                await WithScriptInstallAsync(async (home, feed, key, context) =>
                {
                    feed.Latest = "3.0.0";
                    StringWriter output = new StringWriter();
                    MuxAssert.AreEqual(0, UpdateCommand.Run(Array.Empty<string>(), output, new StringWriter(), context), "exit");
                    MuxAssert.Contains(Loc.T("cli.update.upToDate", "3.0.0"), output.ToString(), "message");
                    await Task.CompletedTask.ConfigureAwait(false);
                }).ConfigureAwait(false);
            });
            add("CommandRefusesTamperedRelease", "mux update reports a tampered release, exits 1, and changes nothing", async (CancellationToken ct) =>
            {
                await WithScriptInstallAsync(async (home, feed, key, context) =>
                {
                    feed.Latest = "3.1.0";
                    UpdateTestSupport.Publish(feed, new TestMinisignKey(), "3.1.0", UpdateTestSupport.UnixRid, UpdateTestSupport.TarGz("evil"));
                    StringWriter error = new StringWriter();
                    MuxAssert.AreEqual(UpdateCommand.FailedExitCode, UpdateCommand.Run(new[] { "--version", "3.1.0" }, new StringWriter(), error, context), "exit");
                    MuxAssert.Contains("mux trusts only key", error.ToString(), "why");
                    MuxAssert.AreEqual("old 3.0.0", File.ReadAllText(Path.Combine(home, ".local", "bin", "mux")), "unchanged");
                    await Task.CompletedTask.ConfigureAwait(false);
                }).ConfigureAwait(false);
            });
            add("CommandPackageManagerInstall", "mux update on a Homebrew install prints the brew command and never downloads", async (CancellationToken ct) =>
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    string config = UpdateTestSupport.TempFolder();
                    try
                    {
                        feed.Latest = "3.1.0";
                        InstallInfo brew = new InstallInfo { Method = InstallMethodEnum.Homebrew };
                        UpdateCommandContext context = new UpdateCommandContext { ConfigDirectory = config, Options = () => UpdateTestSupport.Options(brew, "3.0.0", feed, new TestMinisignKey().PublicKey) };
                        StringWriter output = new StringWriter();
                        MuxAssert.AreEqual(0, UpdateCommand.Run(Array.Empty<string>(), output, new StringWriter(), context), "exit");
                        MuxAssert.Contains("brew upgrade mux", output.ToString(), "command");
                        MuxAssert.AreEqual(0, feed.CountRequests("/download/"), "no download");
                        InstallInfo app = new InstallInfo { Method = InstallMethodEnum.MacApp };
                        context.Options = () => UpdateTestSupport.Options(app, "3.0.0", feed, new TestMinisignKey().PublicKey);
                        StringWriter appOut = new StringWriter();
                        UpdateCommand.Run(Array.Empty<string>(), appOut, new StringWriter(), context);
                        MuxAssert.Contains(feed.BaseUrl + "/tag/v3.1.0", appOut.ToString(), "download link for the app");
                    }
                    finally
                    {
                        UpdateTestSupport.Cleanup(config);
                    }
                }

                await Task.CompletedTask.ConfigureAwait(false);
            });
            add("CommandOffline", "mux update --check with no network exits 1 with a clear message", async (CancellationToken ct) =>
            {
                string config = UpdateTestSupport.TempFolder();
                try
                {
                    UpdateCommandContext context = new UpdateCommandContext { ConfigDirectory = config, Options = () => new UpdateServiceOptions { Install = new InstallInfo(), CurrentVersion = "3.0.0", BaseUrl = "http://127.0.0.1:9/releases", GetEnvironment = n => null } };
                    StringWriter error = new StringWriter();
                    MuxAssert.AreEqual(UpdateCommand.FailedExitCode, UpdateCommand.Run(new[] { "--check" }, new StringWriter(), error, context), "exit");
                    MuxAssert.Contains(Loc.T("cli.update.checkFailed", string.Empty).Trim(), error.ToString(), "message");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(config);
                }

                await Task.CompletedTask.ConfigureAwait(false);
            });
            addSync("CommandUsageErrors", "Unknown options, bad versions, and --json without --check are usage errors (exit 2)", () =>
            {
                UpdateCommandContext context = new UpdateCommandContext { ConfigDirectory = Path.GetTempPath(), Options = () => throw new InvalidOperationException("must not be called") };
                foreach (string[] args in new[] { new[] { "--bogus" }, new[] { "--version", "../x" }, new[] { "--version=nope" }, new[] { "--json" } })
                {
                    StringWriter error = new StringWriter();
                    MuxAssert.AreEqual(UpdateCommand.UsageExitCode, UpdateCommand.Run(args, new StringWriter(), error, context), string.Join(" ", args));
                    MuxAssert.IsTrue(error.ToString().Length > 0, "explains " + string.Join(" ", args));
                }
            });
            addSync("NoticeLines", "The start-up notice says how each kind of install updates, and is silent when current", () =>
            {
                UpdateCheckResult script = new UpdateCheckResult { CurrentVersion = "3.0.0", LatestVersion = "3.1.0", UpdateAvailable = true, CanSelfUpdate = true };
                MuxAssert.Contains(Loc.T("cli.update.noticeRun"), UpdateNotice.Line(script), "script");
                UpdateCheckResult brew = new UpdateCheckResult { CurrentVersion = "3.0.0", LatestVersion = "3.1.0", UpdateAvailable = true, UpdateCommand = "brew upgrade mux" };
                MuxAssert.Contains("brew upgrade mux", UpdateNotice.Line(brew), "brew");
                UpdateCheckResult app = new UpdateCheckResult { CurrentVersion = "3.0.0", LatestVersion = "3.1.0", UpdateAvailable = true, ReleaseUrl = "https://example.invalid/r" };
                MuxAssert.Contains("https://example.invalid/r", UpdateNotice.Line(app), "download");
                MuxAssert.IsNull(UpdateNotice.Line(new UpdateCheckResult { CurrentVersion = "3.1.0", LatestVersion = "3.1.0" }), "silent when current");
            });
            add("NoticeShowAndRefresh", "At start-up the notice comes from the record, and the background check runs only when allowed", async (CancellationToken ct) =>
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    string config = UpdateTestSupport.TempFolder();
                    try
                    {
                        feed.Latest = "3.2.0";
                        new UpdateCheckRecord { LatestVersion = "3.1.0", CheckedUtc = DateTime.UtcNow, LastAttemptUtc = DateTime.UtcNow.AddDays(-2) }.TrySave(UpdateCheckRecord.PathIn(config));
                        UpdateCommandContext context = new UpdateCommandContext { ConfigDirectory = config, Options = () => UpdateTestSupport.Options(new InstallInfo { Method = InstallMethodEnum.Homebrew }, "3.0.0", feed, new TestMinisignKey().PublicKey) };
                        StringWriter output = new StringWriter();
                        Task<UpdateCheckResult?>? off = UpdateNotice.ShowAndRefresh(output, context, new UpdateSettings());
                        MuxAssert.Contains("3.1.0", output.ToString(), "notice from the record");
                        MuxAssert.IsNull(off == null ? null : await off.ConfigureAwait(false), "auto + brew: no background check");
                        MuxAssert.AreEqual(0, feed.Requests.Count, "no request");
                        Task<UpdateCheckResult?>? on = UpdateNotice.ShowAndRefresh(new StringWriter(), context, new UpdateSettings { AutoCheck = "on" });
                        UpdateCheckResult? refreshed = on == null ? null : await on.ConfigureAwait(false);
                        MuxAssert.AreEqual("3.2.0", refreshed?.LatestVersion, "background check ran");
                        MuxAssert.AreEqual("3.2.0", UpdateCheckRecord.Load(UpdateCheckRecord.PathIn(config)).LatestVersion, "record refreshed");
                    }
                    finally
                    {
                        UpdateTestSupport.Cleanup(config);
                    }
                }
            });
            addSync("VerbRegistered", "update is a top-level verb, listed in the help in every locale", () =>
            {
                MuxAssert.IsTrue(TopLevelVerbs.Handles(new[] { "update", "--check" }), "update");
                MuxAssert.IsTrue(TopLevelVerbs.Handles(new[] { "AGENT" }), "agent");
                MuxAssert.IsTrue(TopLevelVerbs.Handles(new[] { "cloud" }), "cloud");
                MuxAssert.IsFalse(TopLevelVerbs.Handles(new[] { "fix the update logic" }), "a prompt is not a verb");
                MuxAssert.IsFalse(TopLevelVerbs.Handles(Array.Empty<string>()), "nothing");
                foreach (string dir in Directory.GetDirectories(Test.Shared.Support.RepositoryRoot.Combine("src/Mux.Localization/Catalog")))
                {
                    using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "cli.json"))))
                    {
                        MuxAssert.Contains("mux update [--check] [--version <v>]", doc.RootElement.GetProperty("cli.help.text").GetString(), Path.GetFileName(dir) + " help");
                    }
                }
            });
            addSync("ProgramDispatchesUpdate", "mux update reaches the update command from Program.Main", () =>
            {
                MuxAssert.AreEqual(UpdateCommand.UsageExitCode, Mux.Cli.Program.Main(new[] { "update", "--bogus-flag" }), "usage error from the update verb");
            });
        }

        #endregion

        #region Private-Methods

        private static async Task WithScriptInstallAsync(Func<string, ReleaseFeedServer, TestMinisignKey, UpdateCommandContext, Task> body)
        {
            if (OperatingSystem.IsWindows()) return;
            string home = UpdateTestSupport.TempFolder();
            try
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    TestMinisignKey key = new TestMinisignKey();
                    InstallInfo install = UpdateTestSupport.UnixInstall(home, "3.0.0", feed.BaseUrl);
                    string config = Path.Combine(home, "config");
                    UpdateCommandContext context = new UpdateCommandContext { ConfigDirectory = config, Options = () => UpdateTestSupport.Options(install, "3.0.0", feed, key.PublicKey) };
                    await body(home, feed, key, context).ConfigureAwait(false);
                }
            }
            finally
            {
                UpdateTestSupport.Cleanup(home);
            }
        }

        #endregion
    }
}
