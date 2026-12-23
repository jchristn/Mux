namespace Test.Shared.Suites.Update
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using Mux.Core.Setup;
    using Mux.Server;
    using Mux.Server.Routes;
    using Test.Shared.Support;

    /// <summary>
    /// <c>GET /v3.0/api/update</c>: answers from the shared record without network, refreshes on request, reports
    /// failures in the body, and requires a credential.
    /// </summary>
    public static class UpdateRouteCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("RouteCachedAndRefresh", "GET /update answers from the record without network, and refresh=true checks the feed now", async (CancellationToken ct) =>
            {
                using (ReleaseFeedServer feed = new ReleaseFeedServer())
                {
                    string config = UpdateTestSupport.TempFolder();
                    try
                    {
                        feed.Latest = "3.4.0";
                        new UpdateCheckRecord { LatestVersion = "3.1.0", CheckedUtc = DateTime.UtcNow, LastAttemptUtc = DateTime.UtcNow }.TrySave(UpdateCheckRecord.PathIn(config));
                        InstallInfo brew = new InstallInfo { Method = InstallMethodEnum.Homebrew };
                        UpdateRoutes routes = new UpdateRoutes(() => new UpdateNotifier(config, () => UpdateTestSupport.Options(brew, "3.0.0", feed, new TestMinisignKey().PublicKey)), () => new UpdateSettings());
                        UpdateCheckResult cached = (UpdateCheckResult)await routes.StatusAsync(false, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("3.1.0", cached.LatestVersion, "cached");
                        MuxAssert.IsTrue(cached.UpdateAvailable, "available");
                        MuxAssert.AreEqual("brew upgrade mux", cached.UpdateCommand, "command");
                        MuxAssert.IsFalse(cached.CanSelfUpdate, "brew never self-updates");
                        await Task.Delay(200, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual(0, feed.Requests.Count, "no network for a plain call");

                        UpdateCheckResult fresh = (UpdateCheckResult)await routes.StatusAsync(true, ct).ConfigureAwait(false);
                        MuxAssert.AreEqual("3.4.0", fresh.LatestVersion, "refreshed");
                        MuxAssert.AreEqual(feed.BaseUrl + "/tag/v3.4.0", fresh.ReleaseUrl, "release page");
                    }
                    finally
                    {
                        UpdateTestSupport.Cleanup(config);
                    }
                }
            });
            add("RouteRefreshOffline", "refresh=true with the feed unreachable reports the error and keeps the last answer", async (CancellationToken ct) =>
            {
                string config = UpdateTestSupport.TempFolder();
                try
                {
                    new UpdateCheckRecord { LatestVersion = "3.1.0", CheckedUtc = DateTime.UtcNow, LastAttemptUtc = DateTime.UtcNow }.TrySave(UpdateCheckRecord.PathIn(config));
                    UpdateServiceOptions options = new UpdateServiceOptions { Install = new InstallInfo(), CurrentVersion = "3.0.0", BaseUrl = "http://127.0.0.1:9/releases", GetEnvironment = n => null };
                    UpdateRoutes routes = new UpdateRoutes(() => new UpdateNotifier(config, () => options), () => new UpdateSettings());
                    UpdateCheckResult result = (UpdateCheckResult)await routes.StatusAsync(true, ct).ConfigureAwait(false);
                    MuxAssert.IsNotNull(result.Error, "error reported");
                    MuxAssert.AreEqual("3.1.0", UpdateCheckRecord.Load(UpdateCheckRecord.PathIn(config)).LatestVersion, "last answer kept");
                }
                finally
                {
                    UpdateTestSupport.Cleanup(config);
                }
            });
            add("RouteOverHttp", "The real server serves GET /v3.0/api/update to an authenticated caller and refuses an anonymous one", async (CancellationToken ct) =>
            {
                string root = UpdateTestSupport.TempFolder();
                MuxServer? server = null;
                try
                {
                    RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = "testkey123" };
                    List<EndpointConfig> endpoints = new List<EndpointConfig>();
                    int port = 0;
                    for (int attempt = 0; attempt < 10 && server == null; attempt++)
                    {
                        port = StubHttpServer.FreeLoopbackPort();
                        rest.Port = port;
                        MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(Path.Combine(root, "sessions")), () => endpoints, null);
                        try { candidate.Start(); server = candidate; }
                        catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                    }

                    MuxAssert.IsNotNull(server, "server bound");
                    string url = "http://127.0.0.1:" + port + "/v3.0/api/update";
                    using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) })
                    {
                        for (int attempt = 0; attempt < 20; attempt++)
                        {
                            try { await http.GetAsync("http://127.0.0.1:" + port + "/v3.0/api/health", ct).ConfigureAwait(false); break; }
                            catch (Exception) { await Task.Delay(100, ct).ConfigureAwait(false); }
                        }

                        using (HttpResponseMessage anonymous = await http.GetAsync(url, ct).ConfigureAwait(false))
                        {
                            MuxAssert.AreEqual(401, (int)anonymous.StatusCode, "anonymous refused");
                        }

                        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "testkey123");
                        using (HttpResponseMessage ok = await http.GetAsync(url, ct).ConfigureAwait(false))
                        {
                            string body = await ok.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                            MuxAssert.AreEqual(200, (int)ok.StatusCode, "ok: " + body);
                            using (JsonDocument doc = JsonDocument.Parse(body))
                            {
                                MuxAssert.IsTrue(doc.RootElement.TryGetProperty("currentVersion", out JsonElement _), "currentVersion: " + body);
                                MuxAssert.IsTrue(doc.RootElement.TryGetProperty("installMethod", out JsonElement _), "installMethod: " + body);
                                MuxAssert.IsTrue(doc.RootElement.TryGetProperty("canSelfUpdate", out JsonElement _), "canSelfUpdate: " + body);
                            }
                        }
                    }
                }
                finally
                {
                    server?.Dispose();
                    UpdateTestSupport.Cleanup(root);
                }
            });
        }

        #endregion
    }
}
