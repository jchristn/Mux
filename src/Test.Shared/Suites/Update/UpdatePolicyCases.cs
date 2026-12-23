namespace Test.Shared.Suites.Update
{
    using System;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Setup;

    /// <summary>
    /// The opt-outs, the settings group, the daily background check and its record, and checks against a feed that is
    /// current, newer, broken, or offline.
    /// </summary>
    public static class UpdatePolicyCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            addSync("PolicyMatrix", "Background checks: auto only for one-line installs, on for all, off for none, MUX_NO_UPDATE always wins", () =>
            {
                InstallInfo script = new InstallInfo { Method = InstallMethodEnum.InstallScript, Record = new InstallRecord { Method = "install-script" } };
                InstallInfo brew = new InstallInfo { Method = InstallMethodEnum.Homebrew };
                Func<string, string?> none = n => null;
                MuxAssert.IsTrue(UpdatePolicy.AllowsBackgroundCheck(new UpdateSettings(), script, none), "auto + script");
                MuxAssert.IsFalse(UpdatePolicy.AllowsBackgroundCheck(new UpdateSettings(), brew, none), "auto + brew");
                MuxAssert.IsTrue(UpdatePolicy.AllowsBackgroundCheck(null, script, none), "null settings are auto");
                MuxAssert.IsTrue(UpdatePolicy.AllowsBackgroundCheck(new UpdateSettings { AutoCheck = "on" }, brew, none), "on + brew");
                MuxAssert.IsFalse(UpdatePolicy.AllowsBackgroundCheck(new UpdateSettings { AutoCheck = "off" }, script, none), "off + script");
                foreach (string value in new[] { "1", "true", "TRUE", " yes " })
                {
                    MuxAssert.IsFalse(UpdatePolicy.AllowsBackgroundCheck(new UpdateSettings { AutoCheck = "on" }, script, n => n == "MUX_NO_UPDATE" ? value : null), "MUX_NO_UPDATE=" + value);
                }

                foreach (string value in new[] { "0", "false", "", "no" })
                {
                    MuxAssert.IsTrue(UpdatePolicy.AllowsBackgroundCheck(new UpdateSettings(), script, n => n == "MUX_NO_UPDATE" ? value : null), "MUX_NO_UPDATE=" + value + " does not disable");
                }
            });
            addSync("SettingsGroup", "update.autoCheck normalizes, serializes, survives normalization, and is in the settings catalog", () =>
            {
                MuxAssert.AreEqual("auto", new UpdateSettings().AutoCheck, "default");
                MuxAssert.AreEqual("on", new UpdateSettings { AutoCheck = " ON " }.AutoCheck, "case and spaces");
                MuxAssert.AreEqual("auto", new UpdateSettings { AutoCheck = "sometimes" }.AutoCheck, "unknown is auto");
                MuxAssert.AreEqual("auto", new UpdateSettings { AutoCheck = null! }.AutoCheck, "null is auto");
                MuxSettings settings = new MuxSettings();
                settings.Update.AutoCheck = "off";
                string json = JsonSerializer.Serialize(settings);
                MuxAssert.Contains("\"update\":{\"autoCheck\":\"off\"}", json, "json shape");
                MuxSettings back = JsonSerializer.Deserialize<MuxSettings>(json)!;
                MuxAssert.AreEqual("off", back.Update.AutoCheck, "round trip");
                settings.Update = null!;
                MuxAssert.AreEqual("auto", settings.Update.AutoCheck, "null assigns defaults");
                MuxSettings source = new MuxSettings();
                source.Update.AutoCheck = "on";
                MuxSettings normalized = SettingsNormalizer.Normalize(source);
                MuxAssert.AreEqual("on", normalized.Update.AutoCheck, "normalizer copies the group");
                MuxAssert.IsFalse(ReferenceEquals(source.Update, normalized.Update), "normalizer clones it");
                Mux.Server.Administration.SettingsField? field = null;
                foreach (Mux.Server.Administration.SettingsField f in Mux.Server.Administration.SettingsCatalog.All) if (f.Path == "update.autoCheck") field = f;
                MuxAssert.IsNotNull(field, "catalog field");
            });
            addSync("RecordDue", "A check is due when never tried, a day has passed, or the clock went backwards", () =>
            {
                DateTime now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
                MuxAssert.IsTrue(new UpdateCheckRecord().IsDue(now, TimeSpan.FromHours(24)), "never");
                MuxAssert.IsFalse(new UpdateCheckRecord { LastAttemptUtc = now.AddHours(-23) }.IsDue(now, TimeSpan.FromHours(24)), "23 hours");
                MuxAssert.IsTrue(new UpdateCheckRecord { LastAttemptUtc = now.AddHours(-24) }.IsDue(now, TimeSpan.FromHours(24)), "24 hours");
                MuxAssert.IsTrue(new UpdateCheckRecord { LastAttemptUtc = now.AddDays(3) }.IsDue(now, TimeSpan.FromHours(24)), "future attempt");
                string temp = UpdateTestSupport.TempFolder();
                try
                {
                    string path = UpdateCheckRecord.PathIn(temp);
                    MuxAssert.IsNull(UpdateCheckRecord.Load(path).LatestVersion, "missing file is empty");
                    File.WriteAllText(path, "{broken");
                    MuxAssert.IsNull(UpdateCheckRecord.Load(path).LastAttemptUtc, "corrupt file is empty");
                    MuxAssert.IsTrue(new UpdateCheckRecord { LatestVersion = "3.1.0", LastAttemptUtc = now }.TrySave(path), "saved");
                    MuxAssert.AreEqual("3.1.0", UpdateCheckRecord.Load(path).LatestVersion, "round trip");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(temp);
                }
            });
            add("CheckFindsNewer", "A check against the feed reports the newer release, its page, and how this install updates", async (CancellationToken ct) =>
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    feed.Latest = "3.2.0";
                    InstallInfo brew = new InstallInfo { Method = InstallMethodEnum.Homebrew };
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(brew, "3.1.0", feed, new TestMinisignKey().PublicKey)))
                    {
                        UpdateCheckResult result = await service.CheckAsync(ct).ConfigureAwait(false);
                        MuxAssert.IsNull(result.Error, "no error");
                        MuxAssert.IsTrue(result.UpdateAvailable, "available");
                        MuxAssert.AreEqual("3.2.0", result.LatestVersion, "latest");
                        MuxAssert.AreEqual(feed.BaseUrl + "/tag/v3.2.0", result.ReleaseUrl, "page");
                        MuxAssert.AreEqual("homebrew", result.InstallMethod, "method");
                        MuxAssert.AreEqual("brew upgrade mux", result.UpdateCommand, "command");
                        MuxAssert.IsFalse(result.CanSelfUpdate, "not self");
                        MuxAssert.IsNotNull(result.CheckedUtc, "time");
                    }

                    feed.Latest = "3.1.0";
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(new InstallInfo(), "3.1.0", feed, new TestMinisignKey().PublicKey)))
                    {
                        MuxAssert.IsFalse((await service.CheckAsync(ct).ConfigureAwait(false)).UpdateAvailable, "current is not an update");
                    }

                    feed.Latest = "3.2.0-beta.1";
                    using (UpdateService service = new UpdateService(UpdateTestSupport.Options(new InstallInfo(), "3.2.0", feed, new TestMinisignKey().PublicKey)))
                    {
                        MuxAssert.IsFalse((await service.CheckAsync(ct).ConfigureAwait(false)).UpdateAvailable, "a pre-release of the running version is older");
                    }
                }
            });
            add("CheckOfflineIsQuiet", "A check with the feed offline reports an error instead of throwing", async (CancellationToken ct) =>
            {
                UpdateServiceOptions options = new UpdateServiceOptions { Install = new InstallInfo(), CurrentVersion = "3.1.0", BaseUrl = "http://127.0.0.1:" + ClosedPort() + "/releases", TrustedKey = new TestMinisignKey().PublicKey, GetEnvironment = n => null };
                using (UpdateService service = new UpdateService(options))
                {
                    UpdateCheckResult result = await service.CheckAsync(ct).ConfigureAwait(false);
                    MuxAssert.IsNotNull(result.Error, "error reported");
                    MuxAssert.Contains("Could not reach", result.Error, "explains");
                    MuxAssert.IsFalse(result.UpdateAvailable, "no update");
                    MuxAssert.IsNull(result.LatestVersion, "unknown latest");
                }
            });
            add("CheckWithoutRelease", "A feed whose latest page names no release reports an error", async (CancellationToken ct) =>
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                using (UpdateService service = new UpdateService(UpdateTestSupport.Options(new InstallInfo(), "3.1.0", feed, new TestMinisignKey().PublicKey)))
                {
                    feed.Latest = null;
                    MuxAssert.Contains("HTTP 404", (await service.CheckAsync(ct).ConfigureAwait(false)).Error, "404");
                    feed.Latest = "not-a-version";
                    MuxAssert.Contains("Could not find the latest release", (await service.CheckAsync(ct).ConfigureAwait(false)).Error, "bad tag");
                }
            });
            add("BaseUrlPrecedence", "The feed is the option, then MUX_UPDATE_BASE_URL, then the install record, then GitHub", async (CancellationToken ct) =>
            {
                await Task.CompletedTask.ConfigureAwait(false);
                InstallInfo recorded = new InstallInfo { Method = InstallMethodEnum.InstallScript, Record = new InstallRecord { Method = "install-script", BaseUrl = "http://127.0.0.1:3/releases" } };
                using (UpdateService a = new UpdateService(new UpdateServiceOptions { Install = recorded, BaseUrl = "http://127.0.0.1:1/releases/", GetEnvironment = n => "http://127.0.0.1:2/releases" })) MuxAssert.AreEqual("http://127.0.0.1:1/releases", a.BaseUrl, "option, trailing slash trimmed");
                using (UpdateService b = new UpdateService(new UpdateServiceOptions { Install = recorded, GetEnvironment = n => n == "MUX_UPDATE_BASE_URL" ? "http://127.0.0.1:2/releases" : null })) MuxAssert.AreEqual("http://127.0.0.1:2/releases", b.BaseUrl, "environment");
                using (UpdateService c = new UpdateService(new UpdateServiceOptions { Install = recorded, GetEnvironment = n => null })) MuxAssert.AreEqual("http://127.0.0.1:3/releases", c.BaseUrl, "record");
                using (UpdateService d = new UpdateService(new UpdateServiceOptions { Install = new InstallInfo(), GetEnvironment = n => null })) MuxAssert.AreEqual(ReleaseFeed.DefaultBaseUrl, d.BaseUrl, "default");
                MuxAssert.Throws<ArgumentException>(() => new UpdateService(new UpdateServiceOptions { BaseUrl = "file:///etc", GetEnvironment = n => null }), "non-http refused");
            });
            add("NotifierPolicyOffMakesNoRequest", "With background checks off, the notifier never touches the network", async (CancellationToken ct) =>
            {
                await WithNotifierAsync(async (feed, notifier, config) =>
                {
                    MuxAssert.IsNull(await notifier.RefreshIfDueAsync(new UpdateSettings { AutoCheck = "off" }, ct).ConfigureAwait(false), "no check");
                    MuxAssert.IsNull(await notifier.RefreshIfDueAsync(new UpdateSettings(), ct).ConfigureAwait(false), "auto + not a script install");
                    MuxAssert.AreEqual(0, feed.Requests.Count, "no requests");
                    MuxAssert.IsFalse(File.Exists(UpdateCheckRecord.PathIn(config)), "nothing recorded");
                }, InstallMethodEnum.Homebrew).ConfigureAwait(false);
            });
            add("NotifierDailyCheck", "The notifier checks once, records the answer, then waits a day; the cache answers without the network", async (CancellationToken ct) =>
            {
                await WithNotifierAsync(async (feed, notifier, config) =>
                {
                    feed.Latest = "3.2.0";
                    UpdateCheckResult? first = await notifier.RefreshIfDueAsync(new UpdateSettings { AutoCheck = "on" }, ct).ConfigureAwait(false);
                    MuxAssert.IsNotNull(first, "checked");
                    MuxAssert.IsTrue(first!.UpdateAvailable, "available");
                    int requests = feed.Requests.Count;
                    MuxAssert.IsNull(await notifier.RefreshIfDueAsync(new UpdateSettings { AutoCheck = "on" }, ct).ConfigureAwait(false), "not due again");
                    MuxAssert.AreEqual(requests, feed.Requests.Count, "no second request");
                    UpdateCheckResult cached = notifier.Cached();
                    MuxAssert.IsTrue(cached.UpdateAvailable, "cache says available");
                    MuxAssert.AreEqual("3.2.0", cached.LatestVersion, "cached version");
                    MuxAssert.AreEqual(requests, feed.Requests.Count, "cache uses no network");
                }, InstallMethodEnum.Homebrew).ConfigureAwait(false);
            });
            add("NotifierOfflineKeepsLastAnswer", "An offline check is quiet, counts as an attempt, and keeps the last good answer", async (CancellationToken ct) =>
            {
                string config = UpdateTestSupport.TempFolder();
                try
                {
                    DateTime now = DateTime.UtcNow;
                    new UpdateCheckRecord { LatestVersion = "3.2.0", CheckedUtc = now.AddDays(-2), LastAttemptUtc = now.AddDays(-2) }.TrySave(UpdateCheckRecord.PathIn(config));
                    UpdateNotifier notifier = new UpdateNotifier(config, () => new UpdateServiceOptions { Install = new InstallInfo { Method = InstallMethodEnum.Unknown }, CurrentVersion = "3.1.0", BaseUrl = "http://127.0.0.1:" + ClosedPort() + "/releases", GetEnvironment = n => null }, () => now);
                    UpdateCheckResult? result = await notifier.RefreshIfDueAsync(new UpdateSettings { AutoCheck = "on" }, ct).ConfigureAwait(false);
                    MuxAssert.IsNotNull(result?.Error, "error in the result, nothing thrown");
                    UpdateCheckRecord record = UpdateCheckRecord.Load(UpdateCheckRecord.PathIn(config));
                    MuxAssert.AreEqual(now, record.LastAttemptUtc, "attempt recorded");
                    MuxAssert.AreEqual("3.2.0", record.LatestVersion, "last good answer kept");
                    MuxAssert.IsTrue(notifier.Cached().UpdateAvailable, "still shown");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(config);
                }
            });
            add("NotifierEnvironmentOptOut", "MUX_NO_UPDATE stops the background check even when autoCheck is on", async (CancellationToken ct) =>
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    string config = UpdateTestSupport.TempFolder();
                    try
                    {
                        feed.Latest = "3.2.0";
                        UpdateNotifier notifier = new UpdateNotifier(config, () => new UpdateServiceOptions { Install = new InstallInfo(), CurrentVersion = "3.1.0", BaseUrl = feed.BaseUrl, GetEnvironment = n => n == "MUX_NO_UPDATE" ? "1" : null });
                        MuxAssert.IsNull(await notifier.RefreshIfDueAsync(new UpdateSettings { AutoCheck = "on" }, ct).ConfigureAwait(false), "skipped");
                        MuxAssert.AreEqual(0, feed.Requests.Count, "no requests");
                        UpdateCheckResult forced = await notifier.CheckNowAsync(ct).ConfigureAwait(false);
                        MuxAssert.IsTrue(forced.UpdateAvailable, "a check the user asks for still runs");
                    }
                    finally
                    {
                        UpdateTestSupport.Cleanup(config);
                    }
                }
            });
        }

        #endregion

        #region Private-Methods

        private static async Task WithNotifierAsync(Func<ReleaseFeedServer, UpdateNotifier, string, Task> body, InstallMethodEnum method)
        {
            using (ReleaseFeedServer feed = new ReleaseFeedServer())
            {
                string config = UpdateTestSupport.TempFolder();
                try
                {
                    UpdateNotifier notifier = new UpdateNotifier(config, () => new UpdateServiceOptions { Install = new InstallInfo { Method = method }, CurrentVersion = "3.1.0", BaseUrl = feed.BaseUrl, GetEnvironment = n => null });
                    await body(feed, notifier, config).ConfigureAwait(false);
                }
                finally
                {
                    UpdateTestSupport.Cleanup(config);
                }
            }
        }

        private static int ClosedPort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        #endregion
    }
}
