namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Setup;
    using Mux.Core.Startup;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The tray's "Update available" item and the watcher that keeps long-running surfaces told about updates.
    /// </summary>
    public static class UpdateSurfaceCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            addSync("TrayUpdateItem", "The tray shows Update available under the version line, opening the release page, only when newer", () =>
            {
                UpdateCheckResult newer = new UpdateCheckResult { CurrentVersion = "3.1.0", LatestVersion = "3.1.1", UpdateAvailable = true, ReleaseUrl = "https://example.invalid/tag/v3.1.1" };
                List<TrayMenuEntry> menu = AgentMenu.Tray("http://127.0.0.1:8710", null, newer);
                MuxAssert.AreEqual(AgentMenu.VersionLine(), menu[0].Header, "version first");
                MuxAssert.Contains("Update available", menu[1].Header, "update item second");
                MuxAssert.Contains("3.1.1", menu[1].Header, "names the release");
                MuxAssert.AreEqual(TrayCommandEnum.OpenUrl, menu[1].Command, "opens a page, never installs");
                MuxAssert.AreEqual("https://example.invalid/tag/v3.1.1", menu[1].Argument, "release page");
                foreach (TrayMenuEntry entry in menu) MuxAssert.IsFalse(entry.Header.Contains("Install", StringComparison.OrdinalIgnoreCase), "no install item: " + entry.Header);

                int plain = AgentMenu.Tray("http://127.0.0.1:8710", null).Count;
                MuxAssert.AreEqual(plain + 1, menu.Count, "one extra item");
                MuxAssert.AreEqual(plain, AgentMenu.Tray("http://127.0.0.1:8710", null, new UpdateCheckResult { CurrentVersion = "3.1.1", LatestVersion = "3.1.1" }).Count, "nothing when current");
                MuxAssert.AreEqual(plain, AgentMenu.Tray("http://127.0.0.1:8710", null, null).Count, "nothing before a check");
                MuxAssert.IsNull(AgentMenu.UpdateLine(new UpdateCheckResult { UpdateAvailable = true }), "nothing without a version");
                UpdateCheckResult noPage = new UpdateCheckResult { CurrentVersion = "3.1.0", LatestVersion = "3.1.1", UpdateAvailable = true };
                MuxAssert.AreEqual(ReleaseFeed.DefaultBaseUrl + "/latest", AgentMenu.Tray(null, null, noPage)[1].Argument, "falls back to the latest page");
            });
            addSync("DesktopPrompt", "The desktop dialog and About line: available (with the command or a download), current, failed, unchecked; localized", () =>
            {
                LocalizationService localization = new LocalizationService();
                localization.SetActiveLocale("en");
                UpdatePrompt brew = UpdatePrompt.For(new UpdateCheckResult { CurrentVersion = "3.1.0", LatestVersion = "3.1.1", UpdateAvailable = true, UpdateCommand = "brew upgrade mux", ReleaseUrl = "https://example.invalid/r" }, localization);
                MuxAssert.AreEqual("Update available", brew.Title, "title");
                MuxAssert.Contains("3.1.1", brew.Message, "version");
                MuxAssert.Contains("brew upgrade mux", brew.Message, "command");
                MuxAssert.AreEqual("https://example.invalid/r", brew.Url, "opens the release page");
                MuxAssert.Contains("3.1.1", brew.AboutLine, "about line");
                UpdatePrompt app = UpdatePrompt.For(new UpdateCheckResult { CurrentVersion = "3.1.0", LatestVersion = "3.1.1", UpdateAvailable = true }, localization);
                MuxAssert.Contains("release page", app.Message, "download");
                MuxAssert.AreEqual(ReleaseFeed.DefaultBaseUrl + "/latest", app.Url, "fallback page");
                UpdatePrompt current = UpdatePrompt.For(new UpdateCheckResult { CurrentVersion = "3.1.1", LatestVersion = "3.1.1" }, localization);
                MuxAssert.IsNull(current.Url, "nothing to open");
                MuxAssert.AreEqual("Up to date", current.AboutLine, "current");
                UpdatePrompt failed = UpdatePrompt.For(new UpdateCheckResult { CurrentVersion = "3.1.0", Error = "offline" }, localization);
                MuxAssert.Contains("offline", failed.Message, "error shown");
                MuxAssert.IsNull(failed.Url, "nothing to open");
                MuxAssert.AreEqual("Not checked yet", UpdatePrompt.For(new UpdateCheckResult { CurrentVersion = "3.1.0" }, localization).AboutLine, "unchecked");
                localization.SetActiveLocale("de");
                MuxAssert.AreEqual("Update verfügbar", UpdatePrompt.For(new UpdateCheckResult { CurrentVersion = "3.1.0", LatestVersion = "3.1.1", UpdateAvailable = true }, localization).Title, "German");
            });
            add("WatcherReportsAndRespectsPolicy", "The watcher hands over the cached answer, checks only when allowed, and stops on dispose", async (CancellationToken ct) =>
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    string config = UpdateTestSupport.TempFolder();
                    try
                    {
                        feed.Latest = "3.2.0";
                        new UpdateCheckRecord { LatestVersion = "3.1.0", CheckedUtc = DateTime.UtcNow, LastAttemptUtc = DateTime.UtcNow.AddDays(-3) }.TrySave(UpdateCheckRecord.PathIn(config));
                        InstallInfo brew = new InstallInfo { Method = InstallMethodEnum.Homebrew };
                        UpdateNotifier notifier = new UpdateNotifier(config, () => UpdateTestSupport.Options(brew, "3.0.0", feed, new TestMinisignKey().PublicKey));
                        UpdateSettings settings = new UpdateSettings();
                        List<string> seen = new List<string>();
                        TaskCompletionSource<bool> second = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        using (UpdateWatcher watcher = new UpdateWatcher(notifier, () => settings, r =>
                        {
                            lock (seen) { seen.Add(r.LatestVersion ?? "null"); if (seen.Count >= 2) second.TrySetResult(true); }
                            if (seen.Count == 1) settings = new UpdateSettings { AutoCheck = "on" };
                            throw new InvalidOperationException("a throwing callback must not stop the loop");
                        }))
                        {
                            watcher.PollInterval = TimeSpan.FromMilliseconds(1);
                            MuxAssert.AreEqual(TimeSpan.FromSeconds(1), watcher.PollInterval, "clamped to 1 second");
                            Task loop = watcher.Start();
                            MuxAssert.IsTrue(ReferenceEquals(Task.CompletedTask, watcher.Start()), "second start does nothing");
                            Task done = await Task.WhenAny(second.Task, Task.Delay(TimeSpan.FromSeconds(20), ct)).ConfigureAwait(false);
                            MuxAssert.IsTrue(ReferenceEquals(second.Task, done), "two passes reported");
                            watcher.Dispose();
                            await Task.WhenAny(loop, Task.Delay(TimeSpan.FromSeconds(5), ct)).ConfigureAwait(false);
                            MuxAssert.IsTrue(loop.IsCompleted, "loop stopped");
                        }

                        MuxAssert.AreEqual("3.1.0", seen[0], "first pass: auto + brew, no check, cached answer");
                        MuxAssert.AreEqual("3.2.0", seen[1], "second pass: on, checked");
                        MuxAssert.AreEqual(1, feed.CountRequests("/latest"), "network used once");
                    }
                    finally
                    {
                        UpdateTestSupport.Cleanup(config);
                    }
                }
            });
        }

        #endregion
    }
}
