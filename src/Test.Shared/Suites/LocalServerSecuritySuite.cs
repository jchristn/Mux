namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Net.WebSockets;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.Commands;
    using Mux.Core.Models;
    using Mux.Core.Security;
    using Mux.Server;
    using Mux.Server.Dashboard;
    using Mux.Server.Security;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the local server's security hardening (ENDPOINT_SYNC_PLAN.md phase 1): no key in the
    /// dashboard, bootstrap-code sign-in, Host and CORS checks, constant-time key comparison, keys off the command line
    /// and out of WebSocket URLs, failed-auth rate limiting, request ids, the loopback-only cloud login, and relayed
    /// requests. Relay coverage is in <see cref="LocalServerRelaySecurity"/>.
    /// </summary>
    public static class LocalServerSecuritySuite
    {
        #region Private-Members

        private const string Suite = "LocalServerSecurity";
        private const string Key = "mux_SecuritySuiteKey0123456789abcdefghijk";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Local server security: sign-in, Host, CORS, keys, rate limits, request ids", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "DashboardHasNoKey", "The dashboard page never carries the API key, signed in, signed out, or relayed", DashboardHasNoKeyAsync),
                new TestCaseDescriptor(Suite, "BootstrapCodeSingleUse", "A bootstrap code signs the dashboard in once and sets an HttpOnly SameSite=Strict cookie", BootstrapCodeSingleUseAsync),
                new TestCaseDescriptor(Suite, "BootstrapCodeExpires", "Bootstrap codes, tickets, and sessions stop working when they expire", BootstrapCodeExpiresAsync),
                new TestCaseDescriptor(Suite, "HostHeaderRebindingRejected", "A Host header that does not name the server is refused (DNS rebinding)", HostHeaderRebindingRejectedAsync),
                new TestCaseDescriptor(Suite, "CorsClosedByDefault", "No CORS headers unless the origin is listed; '*' is ignored; foreign origins cannot use the cookie", CorsClosedByDefaultAsync),
                new TestCaseDescriptor(Suite, "ConstantTimeCompare", "Keys compare in constant time and are generated from a CSPRNG", ConstantTimeCompareAsync),
                new TestCaseDescriptor(Suite, "KeyNotOnCommandLine", "mux serve takes the key from a file or the environment, warns on --api-key, and has no --no-auth", KeyNotOnCommandLineAsync),
                new TestCaseDescriptor(Suite, "WebSocketTicketsReplaceKeyInUrl", "The WebSocket accepts a single-use ticket or a bearer header, never ?apiKey=", WebSocketTicketsAsync),
                new TestCaseDescriptor(Suite, "FailedAuthRateLimited", "Repeated failed authentication from one source returns 429 with Retry-After", FailedAuthRateLimitedAsync),
                new TestCaseDescriptor(Suite, "RequestIdEchoed", "Every response carries X-Request-Id, echoed into error bodies", RequestIdEchoedAsync),
                new TestCaseDescriptor(Suite, "CloudLoginLoopbackOnly", "Cloud sign-in accepts only a direct loopback caller, never a relayed one", CloudLoginLoopbackOnlyAsync),
                new TestCaseDescriptor(Suite, "RelayedRequestsStillWork", "REST, the dashboard, tickets, and WebSockets work through the Mux Cloud tunnel forwarder", LocalServerRelaySecurity.RelayedRequestsStillWorkAsync)
            });
        }

        #endregion

        #region Private-Methods

        private static async Task DashboardHasNoKeyAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            string cookie = (await f.SignInAsync("{\"ApiKey\":\"" + Key + "\"}", ct).ConfigureAwait(false))!;
            MuxAssert.IsNotNull(cookie, "signed in with the key");
            Dictionary<string, string>[] variants = new Dictionary<string, string>[]
            {
                new Dictionary<string, string>(),
                new Dictionary<string, string> { ["Cookie"] = cookie },
                new Dictionary<string, string> { ["X-Mux-Relay"] = "cloud", ["X-Mux-Base-Path"] = "/m/mch_test" }
            };
            foreach (string path in new string[] { "/dashboard", "/dashboard/", "/dashboard/settings" })
            {
                foreach (Dictionary<string, string> headers in variants)
                {
                    using HttpResponseMessage page = await f.SendAsync(HttpMethod.Get, path, headers.Count == 2 ? Key : null, null, headers, ct).ConfigureAwait(false);
                    string html = await page.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    MuxAssert.AreEqual(200, (int)page.StatusCode, path + " served");
                    MuxAssert.DoesNotContain(Key, html, path + " carries no key");
                    MuxAssert.DoesNotContain("apiKey=", html, "no key in any WebSocket URL");
                    MuxAssert.Contains("<meta name=\"mux-base-path\"", html, "the application page is served");
                }
            }

            foreach (string asset in DashboardAssetsSuite.ReferencedAssets(DashboardAssets.Embedded))
            {
                DashboardAsset file = DashboardAssets.Embedded.Resolve(asset, string.Empty);
                MuxAssert.DoesNotContain(Key, Encoding.UTF8.GetString(file.Content), asset + " carries no key");
            }
        }

        private static async Task BootstrapCodeSingleUseAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            IssuedToken code = f.Server.Security.IssueBootstrapCode();
            using (HttpResponseMessage first = await f.SendAsync(HttpMethod.Post, "/v3.0/api/session", null, "{\"BootstrapCode\":\"" + code.Value + "\"}", null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(200, (int)first.StatusCode, "first use signs in");
                string setCookie = string.Join(";", first.Headers.GetValues("Set-Cookie"));
                MuxAssert.Contains("mux_session_" + f.Port + "=", setCookie, "cookie named for the port");
                MuxAssert.Contains("HttpOnly", setCookie, "HttpOnly");
                MuxAssert.Contains("SameSite=Strict", setCookie, "SameSite=Strict");
                string cookie = setCookie.Split(';')[0];
                using HttpResponseMessage authed = await f.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, new Dictionary<string, string> { ["Cookie"] = cookie }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(200, (int)authed.StatusCode, "the cookie authenticates API calls");
                using HttpResponseMessage who = await f.SendAsync(HttpMethod.Get, "/v3.0/api/session", null, null, new Dictionary<string, string> { ["Cookie"] = cookie }, ct).ConfigureAwait(false);
                MuxAssert.Contains("\"scheme\":\"session\"", await who.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "GET /session reports the scheme");
                using HttpResponseMessage signOut = await f.SendAsync(HttpMethod.Delete, "/v3.0/api/session", null, null, new Dictionary<string, string> { ["Cookie"] = cookie }, ct).ConfigureAwait(false);
                MuxAssert.Contains("Max-Age=0", string.Join(";", signOut.Headers.GetValues("Set-Cookie")), "sign-out clears the cookie");
                using HttpResponseMessage after = await f.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, new Dictionary<string, string> { ["Cookie"] = cookie }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(401, (int)after.StatusCode, "a revoked session no longer authenticates");
            }

            using (HttpResponseMessage second = await f.SendAsync(HttpMethod.Post, "/v3.0/api/session", null, "{\"BootstrapCode\":\"" + code.Value + "\"}", null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(401, (int)second.StatusCode, "second use refused");
            }

            using (HttpResponseMessage anonymous = await f.SendAsync(HttpMethod.Post, "/v3.0/api/bootstrap-codes", null, null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(401, (int)anonymous.StatusCode, "minting a code needs authentication");
            }

            string launch = await DashboardLaunch.RequestUrlAsync(f.BaseUrl, Key, "#settings", ct).ConfigureAwait(false);
            MuxAssert.Contains(f.BaseUrl + "/dashboard#settings&code=", launch, "an out-of-process host mints a code over REST");
            string minted = launch.Substring(launch.IndexOf("code=", StringComparison.Ordinal) + 5);
            MuxAssert.IsNotNull(await f.SignInAsync("{\"BootstrapCode\":\"" + minted + "\"}", ct).ConfigureAwait(false), "the minted code signs in");
            MuxAssert.AreEqual(f.BaseUrl + "/dashboard", await DashboardLaunch.RequestUrlAsync(f.BaseUrl, "wrong", null, ct).ConfigureAwait(false), "a refused key falls back to the sign-in page");
            MuxAssert.Contains("/dashboard#code=", DashboardLaunch.CreateUrl(f.Server, null), "an in-process host builds the URL directly");
            using (HttpResponseMessage both = await f.SendAsync(HttpMethod.Post, "/v3.0/api/session", null, "{\"BootstrapCode\":\"x\",\"ApiKey\":\"y\"}", null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(400, (int)both.StatusCode, "exactly one credential per sign-in");
            }
        }

        private static async Task BootstrapCodeExpiresAsync(CancellationToken ct)
        {
            DateTime now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            OneTimeTokenStore codes = new OneTimeTokenStore(TimeSpan.FromSeconds(60), 64, () => now);
            IssuedToken early = codes.Issue();
            IssuedToken late = codes.Issue();
            now = now.AddSeconds(59);
            MuxAssert.IsTrue(codes.TryConsume(early.Value), "valid within 60 seconds");
            now = now.AddSeconds(2);
            MuxAssert.IsFalse(codes.TryConsume(late.Value), "expired after 60 seconds");
            MuxAssert.IsFalse(codes.TryConsume("not-issued"), "unknown code");
            OneTimeTokenStore sessions = new OneTimeTokenStore(TimeSpan.FromHours(24), 2, () => now);
            IssuedToken s1 = sessions.Issue();
            MuxAssert.IsTrue(sessions.IsValid(s1.Value) && sessions.IsValid(s1.Value), "sessions are not consumed by use");
            sessions.Issue();
            sessions.Issue();
            MuxAssert.AreEqual(2, sessions.Count, "the store is bounded");
            now = now.AddHours(25);
            MuxAssert.IsFalse(sessions.IsValid(s1.Value), "sessions expire");

            using LocalServerFixture f = LocalServerFixture.Start(Key);
            MuxAssert.AreEqual(TimeSpan.FromSeconds(60), f.Server.Security.BootstrapCodes.Lifetime, "server codes live 60 seconds");
            MuxAssert.AreEqual(TimeSpan.FromSeconds(30), f.Server.Security.WebSocketTickets.Lifetime, "tickets live 30 seconds");
            await Task.CompletedTask.ConfigureAwait(false);
        }

        private static async Task HostHeaderRebindingRejectedAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            foreach (string host in new string[] { "rebind.example:" + f.Port, "rebind.example", "127.0.0.1:1", "127.0.0.1.rebind.example:" + f.Port })
            {
                using HttpResponseMessage refused = await f.SendAsync(HttpMethod.Get, "/dashboard", Key, null, new Dictionary<string, string> { ["Host"] = host }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(400, (int)refused.StatusCode, "host " + host + " refused");
                MuxAssert.Contains("InvalidHost", await refused.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "error code");
            }

            using (HttpResponseMessage ok = await f.SendAsync(HttpMethod.Get, "/v3.0/api/health", null, null, new Dictionary<string, string> { ["Host"] = "127.0.0.1:" + f.Port }, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(200, (int)ok.StatusCode, "127.0.0.1 on the port is accepted");
            }

            HostValidator local = new HostValidator("127.0.0.1", 8710, false);
            MuxAssert.IsTrue(local.IsAllowed("127.0.0.1:8710") && local.IsAllowed("[::1]:8710"), "loopback literals");
            MuxAssert.IsFalse(local.IsAllowed("192.168.1.5:8710") || local.IsAllowed(null) || local.IsAllowed("127.0.0.1:8711"), "other hosts, ports, and none");
            HostValidator named = new HostValidator("devbox.lan", 8710, false);
            MuxAssert.IsTrue(named.IsAllowed("DEVBOX.lan:8710"), "the configured bind name");
            HostValidator any = new HostValidator("0.0.0.0", 443, true);
            MuxAssert.IsTrue(any.IsAllowed("192.168.1.5") && any.IsAllowed("[fe80::1]:443"), "a wildcard bind accepts IP literals on the port");
            MuxAssert.IsFalse(any.IsAllowed("rebind.example"), "but never a DNS name it was not configured with");
        }

        private static async Task CorsClosedByDefaultAsync(CancellationToken ct)
        {
            RestServerSettings defaults = new RestServerSettings();
            MuxAssert.AreEqual(0, defaults.AllowedOrigins.Count, "allowedOrigins empty by default");
            defaults.CorsAllowOrigin = "*";
            MuxAssert.AreEqual(0, defaults.EffectiveAllowedOrigins().Count, "a legacy '*' is ignored");
            RestServerSettings roundTrip = JsonSerializer.Deserialize<RestServerSettings>("{\"allowedOrigins\":[\"https://tools.example.test/\"],\"corsAllowOrigin\":\"https://old.example.test\"}")!;
            MuxAssert.AreEqual("https://tools.example.test,https://old.example.test", string.Join(",", roundTrip.EffectiveAllowedOrigins()), "listed and legacy origins");

            using (LocalServerFixture closed = LocalServerFixture.Start(Key, r => r.CorsAllowOrigin = "*"))
            {
                Dictionary<string, string> evil = new Dictionary<string, string> { ["Origin"] = "https://evil.example" };
                using HttpResponseMessage get = await closed.SendAsync(HttpMethod.Get, "/v3.0/api/health", null, null, evil, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(get.Headers.Contains("Access-Control-Allow-Origin"), "no CORS header for an unlisted origin");
                using HttpResponseMessage preflight = await closed.SendAsync(HttpMethod.Options, "/v3.0/api/sessions", null, null, evil, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(403, (int)preflight.StatusCode, "preflight refused");
                MuxAssert.IsFalse(preflight.Headers.Contains("Access-Control-Allow-Origin"), "no CORS header on the preflight");
                using HttpResponseMessage signIn = await closed.SendAsync(HttpMethod.Post, "/v3.0/api/session", null, "{\"ApiKey\":\"" + Key + "\"}", evil, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(403, (int)signIn.StatusCode, "another site cannot sign in from the user's browser");
                string cookie = (await closed.SignInAsync("{\"ApiKey\":\"" + Key + "\"}", ct).ConfigureAwait(false))!;
                using HttpResponseMessage csrf = await closed.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, new Dictionary<string, string> { ["Cookie"] = cookie, ["Origin"] = "http://127.0.0.1:1" }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(401, (int)csrf.StatusCode, "the cookie does not authenticate a foreign origin");
                using HttpResponseMessage same = await closed.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, new Dictionary<string, string> { ["Cookie"] = cookie, ["Origin"] = closed.BaseUrl }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(200, (int)same.StatusCode, "the dashboard's own origin may use it");
            }

            using LocalServerFixture open = LocalServerFixture.Start(Key, r => r.AllowedOrigins = new List<string> { "https://tools.example.test" });
            Dictionary<string, string> listed = new Dictionary<string, string> { ["Origin"] = "https://tools.example.test" };
            using HttpResponseMessage listedGet = await open.SendAsync(HttpMethod.Get, "/v3.0/api/health", null, null, listed, ct).ConfigureAwait(false);
            MuxAssert.AreEqual("https://tools.example.test", listedGet.Headers.GetValues("Access-Control-Allow-Origin").First(), "a listed origin is echoed");
            using HttpResponseMessage listedPreflight = await open.SendAsync(HttpMethod.Options, "/v3.0/api/sessions", null, null, listed, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(204, (int)listedPreflight.StatusCode, "listed preflight allowed");
            MuxAssert.Contains("Authorization", string.Join(",", listedPreflight.Headers.GetValues("Access-Control-Allow-Headers")), "bearer header allowed");
        }

        private static async Task ConstantTimeCompareAsync(CancellationToken ct)
        {
            MuxAssert.IsTrue(SecretComparer.Equal("mux_abc", "mux_abc"), "equal");
            MuxAssert.IsFalse(SecretComparer.Equal("mux_abd", "mux_abc"), "one character differs");
            MuxAssert.IsFalse(SecretComparer.Equal("mux_ab", "mux_abc"), "shorter");
            MuxAssert.IsFalse(SecretComparer.Equal("MUX_ABC", "mux_abc"), "case-sensitive");
            MuxAssert.IsFalse(SecretComparer.Equal(null, "mux_abc") || SecretComparer.Equal(string.Empty, string.Empty), "empty never matches");
            string source = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "Mux.Server", "Security", "LocalServerSecurity.cs"));
            MuxAssert.Contains("SecretComparer.Equal(presented, _ApiKey)", source, "REST auth compares the key in constant time");
            HashSet<string> keys = new HashSet<string>();
            for (int i = 0; i < 50; i++)
            {
                string k = ApiKeyGenerator.GenerateKey();
                MuxAssert.IsTrue(k.StartsWith("mux_", StringComparison.Ordinal) && k.Length == 44 && k.Substring(4).All(char.IsAsciiLetterOrDigit), "format: " + k);
                keys.Add(k);
            }

            MuxAssert.AreEqual(50, keys.Count, "keys are unique");
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using HttpResponseMessage wrong = await f.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", Key.Substring(0, Key.Length - 1), null, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(401, (int)wrong.StatusCode, "a prefix of the key is refused");
            using HttpResponseMessage right = await f.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", Key, null, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)right.StatusCode, "the key is accepted");
            RestServerSettings keyless = new RestServerSettings { Hostname = "127.0.0.1" };
            using MuxServer generated = new MuxServer(keyless, "9.9.9-test", new Mux.Core.Sessions.SessionStore(Path.Combine(f.ConfigDirectory, "s2")), () => new List<EndpointConfig>());
            MuxAssert.IsTrue(keyless.ApiKey != null && keyless.ApiKey.StartsWith("mux_", StringComparison.Ordinal), "a server without a key generates one: it never runs open");
        }

        private static async Task KeyNotOnCommandLineAsync(CancellationToken ct)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-keyfile-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "key");
                File.WriteAllText(file, "mux_fromfile\n");
                ServeOptions fromFile = ServeOptions.Parse(new string[] { "--api-key-file", file, "--port", "9000" });
                MuxAssert.IsNull(fromFile.Error, "no error");
                MuxAssert.AreEqual(0, fromFile.Warnings.Count, "no warning for a key file");
                MuxAssert.AreEqual("mux_fromfile", fromFile.ExplicitApiKey("mux_fromenv"), "the file wins over the environment");
                MuxAssert.AreEqual(9000, fromFile.Port!.Value, "other flags still parse");
                MuxAssert.AreEqual("mux_fromenv", ServeOptions.Parse(new string[0]).ExplicitApiKey("mux_fromenv"), "MUX_REST_APIKEY is used");
                MuxAssert.IsNull(ServeOptions.Parse(new string[0]).ExplicitApiKey(null), "settings.json decides otherwise");
                ServeOptions legacy = ServeOptions.Parse(new string[] { "--api-key", "mux_cli" });
                MuxAssert.AreEqual("mux_cli", legacy.ExplicitApiKey(null), "--api-key still works");
                MuxAssert.Contains("deprecated", legacy.Warnings.FirstOrDefault(), "--api-key warns");
                MuxAssert.Contains("removed", ServeOptions.Parse(new string[] { "--no-auth" }).Error, "--no-auth is gone");
                MuxAssert.IsNotNull(ServeOptions.Parse(new string[] { "--api-key", "a", "--api-key-file", file }).Error, "both forms conflict");
                File.WriteAllText(file, "  ");
                bool threw = false;
                try { fromFile.ExplicitApiKey(null); } catch (IOException) { threw = true; }
                MuxAssert.IsTrue(threw, "an empty key file is an error");
                MuxAssert.IsTrue(ServeOptions.Parse(new string[] { "--open" }).Open, "--open parsed");

                MuxSettings settings = new MuxSettings();
                string? original = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
                Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", dir);
                try
                {
                    ServeOptions none = ServeOptions.Parse(new string[0]);
                    string key = none.ResolveApiKey(settings, null);
                    MuxAssert.IsTrue(none.KeyGenerated && key.StartsWith("mux_", StringComparison.Ordinal), "a missing key is generated");
                    MuxAssert.AreEqual(key, settings.Rest.ApiKey, "and applied");
                }
                finally
                {
                    Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", original);
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }

            await Task.CompletedTask.ConfigureAwait(false);
        }

        private static async Task WebSocketTicketsAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            string wsBase = "ws://127.0.0.1:" + f.Port + "/v3.0/ws";
            MuxAssert.Contains("\"code\":\"Unauthorized\"", await FirstFrameAsync(new ClientWebSocket(), wsBase + "?apiKey=" + Key, ct).ConfigureAwait(false), "the key in the URL is refused");
            MuxAssert.Contains("server_connected", await FirstFrameAsync(TestWebSockets.Bearer(new ClientWebSocket(), Key), wsBase, ct).ConfigureAwait(false), "bearer header accepted");
            string cookie = (await f.SignInAsync("{\"ApiKey\":\"" + Key + "\"}", ct).ConfigureAwait(false))!;
            using HttpResponseMessage issued = await f.SendAsync(HttpMethod.Post, "/v3.0/api/ws-tickets", null, null, new Dictionary<string, string> { ["Cookie"] = cookie, ["Origin"] = f.BaseUrl }, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(201, (int)issued.StatusCode, "the signed-in dashboard gets a ticket");
            using JsonDocument doc = JsonDocument.Parse(await issued.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            string ticket = doc.RootElement.GetProperty("ticket").GetString()!;
            MuxAssert.Contains("server_connected", await FirstFrameAsync(new ClientWebSocket(), wsBase + "?ticket=" + ticket, ct).ConfigureAwait(false), "the ticket opens the socket");
            MuxAssert.Contains("\"code\":\"Unauthorized\"", await FirstFrameAsync(new ClientWebSocket(), wsBase + "?ticket=" + ticket, ct).ConfigureAwait(false), "a ticket works once");
            ClientWebSocket cookieOnly = new ClientWebSocket();
            cookieOnly.Options.SetRequestHeader("Cookie", cookie);
            MuxAssert.Contains("\"code\":\"Unauthorized\"", await FirstFrameAsync(cookieOnly, wsBase, ct).ConfigureAwait(false), "the cookie alone does not open a WebSocket");
        }

        private static async Task FailedAuthRateLimitedAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            for (int i = 0; i < 10; i++)
            {
                using HttpResponseMessage bad = await f.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", "wrong-" + i, null, null, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(401, (int)bad.StatusCode, "attempt " + i + " is a plain 401");
            }

            using HttpResponseMessage blocked = await f.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", Key, null, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(429, (int)blocked.StatusCode, "blocked, even with the right key");
            int retry = int.Parse(blocked.Headers.GetValues("Retry-After").First(), System.Globalization.CultureInfo.InvariantCulture);
            MuxAssert.IsTrue(retry >= 1 && retry <= 60, "Retry-After within the window");
            MuxAssert.Contains("TooManyAttempts", await blocked.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "error code");
            using HttpResponseMessage typed = await f.SendAsync(HttpMethod.Post, "/v3.0/api/session", null, "{\"ApiKey\":\"" + Key + "\"}", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(429, (int)typed.StatusCode, "typed sign-in is blocked too");
            using HttpResponseMessage health = await f.SendAsync(HttpMethod.Get, "/v3.0/api/health", null, null, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)health.StatusCode, "requests without a credential are unaffected");

            DateTime now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            FailedAuthLimiter limiter = new FailedAuthLimiter(3, TimeSpan.FromSeconds(60), () => now);
            for (int i = 0; i < 3; i++) limiter.RecordFailure("10.0.0.1");
            MuxAssert.AreEqual(60, limiter.RetryAfterSeconds("10.0.0.1"), "blocked for the rest of the window");
            MuxAssert.AreEqual(0, limiter.RetryAfterSeconds("10.0.0.2"), "per source");
            now = now.AddSeconds(61);
            MuxAssert.AreEqual(0, limiter.RetryAfterSeconds("10.0.0.1"), "unblocked when the window ends");
        }

        private static async Task RequestIdEchoedAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using HttpResponseMessage unauthorized = await f.SendAsync(HttpMethod.Get, "/v3.0/api/sessions", null, null, null, ct).ConfigureAwait(false);
            string id = unauthorized.Headers.GetValues("X-Request-Id").First();
            MuxAssert.IsTrue(id.StartsWith("req_", StringComparison.Ordinal), "minted id");
            MuxAssert.Contains("\"requestId\":\"" + id + "\"", await unauthorized.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "the 401 body echoes it");
            using HttpResponseMessage next = await f.SendAsync(HttpMethod.Get, "/v3.0/api/health", null, null, null, ct).ConfigureAwait(false);
            MuxAssert.AreNotEqual(id, next.Headers.GetValues("X-Request-Id").First(), "a new id per request");
            using HttpResponseMessage supplied = await f.SendAsync(HttpMethod.Get, "/v3.0/api/nope", Key, null, new Dictionary<string, string> { ["X-Request-Id"] = "client-42.a" }, ct).ConfigureAwait(false);
            MuxAssert.AreEqual("client-42.a", supplied.Headers.GetValues("X-Request-Id").First(), "a well-formed inbound id is echoed");
            MuxAssert.Contains("\"requestId\":\"client-42.a\"", await supplied.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "the 404 body echoes it");
            using HttpResponseMessage hostile = await f.SendAsync(HttpMethod.Get, "/v3.0/api/health", null, null, new Dictionary<string, string> { ["X-Request-Id"] = "bad id<script>" }, ct).ConfigureAwait(false);
            MuxAssert.IsTrue(hostile.Headers.GetValues("X-Request-Id").First().StartsWith("req_", StringComparison.Ordinal), "a malformed inbound id is replaced");
        }

        private static async Task CloudLoginLoopbackOnlyAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            const string body = "{\"Email\":\"dev@example.test\",\"Password\":\"x\",\"ServerUrl\":\"http://127.0.0.1:1\"}";
            using HttpResponseMessage relayed = await f.SendAsync(HttpMethod.Post, "/v3.0/api/cloud/login", Key, body, new Dictionary<string, string> { ["X-Mux-Relay"] = "cloud" }, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(403, (int)relayed.StatusCode, "a relayed call is refused");
            MuxAssert.Contains("only from this machine", await relayed.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "explains why");
            using HttpResponseMessage direct = await f.SendAsync(HttpMethod.Post, "/v3.0/api/cloud/login", Key, "{}", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(400, (int)direct.StatusCode, "a direct loopback call passes the gate (and fails validation)");
            using HttpResponseMessage status = await f.SendAsync(HttpMethod.Get, "/v3.0/api/cloud/status", Key, null, new Dictionary<string, string> { ["X-Mux-Relay"] = "cloud" }, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, (int)status.StatusCode, "other cloud routes stay available to relayed callers (parity)");
        }

        private static async Task<string> FirstFrameAsync(ClientWebSocket socket, string url, CancellationToken ct)
        {
            using (socket)
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await socket.ConnectAsync(new Uri(url), timeout.Token).ConfigureAwait(false);
                byte[] buffer = new byte[8192];
                WebSocketReceiveResult result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                return Encoding.UTF8.GetString(buffer, 0, result.Count);
            }
        }

        #endregion
    }
}
