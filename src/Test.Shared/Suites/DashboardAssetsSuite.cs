namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Server.Dashboard;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for serving the React dashboard (<c>dashboard/</c>, embedded in Mux.Server by the build):
    /// the application page with the relay base path written in, files with their content types and cache policy, the
    /// single-page fallback for client-side routes, 404 for unknown files, and the same over HTTP.
    /// </summary>
    public static class DashboardAssetsSuite
    {
        #region Private-Members

        private const string Suite = "DashboardAssets";
        private const string Key = "mux_DashboardAssetsKey0123456789abcdefghij";
        private const string Index = "<!doctype html>\n<html lang=\"en\">\n  <head>\n    <meta charset=\"UTF-8\" />\n    "
            + "<meta name=\"mux-base-path\" content=\"\" />\n    <script type=\"module\" crossorigin src=\"./assets/index-AbC123.js\"></script>\n"
            + "    <link rel=\"stylesheet\" crossorigin href=\"./assets/index-DeF456.css\">\n  </head>\n  <body><div id=\"root\"></div></body>\n</html>\n";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Dashboard assets: application page, files, cache policy, fallback, 404", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "IndexServed", "The application page is served without caching, with an empty base path and /dashboard/ as its base", IndexServedAsync),
                new TestCaseDescriptor(Suite, "RelayBasePathInjected", "Behind the relay the page carries /m/{machineId}; an unsafe base path is dropped", RelayBasePathInjectedAsync),
                new TestCaseDescriptor(Suite, "AssetsServed", "Files are served with their content types; fingerprinted assets are immutable, the rest revalidate", AssetsServedAsync),
                new TestCaseDescriptor(Suite, "SpaFallback", "Client-side routes without a file extension get the application page", SpaFallbackAsync),
                new TestCaseDescriptor(Suite, "UnknownAsset404", "An unknown file, an unknown asset, or a path that climbs out returns 404", UnknownAsset404Async),
                new TestCaseDescriptor(Suite, "EmbeddedBuild", "The build embeds the dashboard, and every file the page references is present", EmbeddedBuildAsync),
                new TestCaseDescriptor(Suite, "ServedOverHttp", "GET / redirects to /dashboard/; the page, an asset, a route, and a 404 over HTTP", ServedOverHttpAsync)
            });
        }

        /// <summary>
        /// The files an application page references by relative path (<c>./assets/...</c> and other <c>./</c> files).
        /// </summary>
        /// <param name="assets">The dashboard assets.</param>
        /// <returns>Paths relative to the dashboard root, for example <c>/assets/index-abc.js</c>.</returns>
        public static List<string> ReferencedAssets(DashboardAssets assets)
        {
            if (assets == null) throw new ArgumentNullException(nameof(assets));
            string html = Encoding.UTF8.GetString(assets.Resolve("/", string.Empty).Content);
            List<string> paths = new List<string>();
            foreach (Match match in Regex.Matches(html, "(?:src|href)=\"\\./([^\"]+)\""))
            {
                paths.Add("/" + match.Groups[1].Value);
            }

            return paths;
        }

        #endregion

        #region Private-Methods

        private static DashboardAssets Sample()
        {
            Dictionary<string, byte[]> files = new Dictionary<string, byte[]>
            {
                ["index.html"] = Encoding.UTF8.GetBytes(Index),
                ["assets/index-AbC123.js"] = Encoding.UTF8.GetBytes("console.log(1);"),
                ["assets/index-DeF456.css"] = Encoding.UTF8.GetBytes("body{}"),
                ["/theme-init.js"] = Encoding.UTF8.GetBytes("void 0;"),
                ["icon-green.png"] = new byte[] { 0x89, 0x50, 0x4E, 0x47 },
                ["assets\\font-1a2b.woff2"] = new byte[] { 1, 2, 3 }
            };
            return new DashboardAssets(files);
        }

        private static string Text(DashboardAsset asset)
        {
            return Encoding.UTF8.GetString(asset.Content);
        }

        private static Task IndexServedAsync(CancellationToken ct)
        {
            DashboardAssets assets = Sample();
            MuxAssert.IsTrue(assets.IsBuilt, "the sample is built");
            foreach (string path in new string[] { string.Empty, "/", "/index.html" })
            {
                DashboardAsset page = assets.Resolve(path, null);
                MuxAssert.AreEqual(200, page.StatusCode, "'" + path + "' served");
                MuxAssert.AreEqual("text/html; charset=utf-8", page.ContentType, "html content type");
                MuxAssert.AreEqual("no-store", page.CacheControl, "the page is never cached (it carries the base path)");
                MuxAssert.Contains("<meta name=\"mux-base-path\" content=\"\" />", Text(page), "no relay base path");
                MuxAssert.Contains("<head>\n    <base href=\"/dashboard/\" />", Text(page), "relative files resolve under /dashboard/");
            }

            DashboardAssets none = new DashboardAssets(new Dictionary<string, byte[]>());
            MuxAssert.IsFalse(none.IsBuilt, "an empty set is not built");
            DashboardAsset fallback = none.Resolve("/", null);
            MuxAssert.AreEqual(200, fallback.StatusCode, "an unbuilt dashboard still answers");
            MuxAssert.Contains("npm ci", Text(fallback), "and says how to build it");
            return Task.CompletedTask;
        }

        private static Task RelayBasePathInjectedAsync(CancellationToken ct)
        {
            DashboardAssets assets = Sample();
            string page = Text(assets.Resolve("/endpoints", "/m/mch_abc"));
            MuxAssert.Contains("<meta name=\"mux-base-path\" content=\"/m/mch_abc\" />", page, "relay base path written in");
            MuxAssert.Contains("<base href=\"/m/mch_abc/dashboard/\" />", page, "files load through the relay");
            foreach (string hostile in new string[] { "/m/x\"><script>alert(1)</script>", "javascript:alert(1)", "//evil.example", "/m/../x" })
            {
                string safe = Text(assets.Resolve("/", hostile));
                MuxAssert.Contains("<meta name=\"mux-base-path\" content=\"\" />", safe, "unsafe base path dropped: " + hostile);
                MuxAssert.DoesNotContain("<script>alert", safe, "nothing injected: " + hostile);
            }

            return Task.CompletedTask;
        }

        private static Task AssetsServedAsync(CancellationToken ct)
        {
            DashboardAssets assets = Sample();
            DashboardAsset js = assets.Resolve("/assets/index-AbC123.js", null);
            MuxAssert.AreEqual(200, js.StatusCode, "script served");
            MuxAssert.AreEqual("text/javascript; charset=utf-8", js.ContentType, "script content type");
            MuxAssert.AreEqual(DashboardAssets.ImmutableCache, js.CacheControl, "fingerprinted script cached for a year");
            MuxAssert.AreEqual("console.log(1);", Text(js), "script bytes");

            DashboardAsset css = assets.Resolve("assets/index-DeF456.css", null);
            MuxAssert.AreEqual("text/css; charset=utf-8", css.ContentType, "stylesheet content type");
            MuxAssert.AreEqual(DashboardAssets.ImmutableCache, css.CacheControl, "fingerprinted stylesheet immutable");

            DashboardAsset font = assets.Resolve("/assets/font-1a2b.woff2", null);
            MuxAssert.AreEqual("font/woff2", font.ContentType, "backslash names normalized; font content type");

            DashboardAsset theme = assets.Resolve("/theme-init.js", null);
            MuxAssert.AreEqual(200, theme.StatusCode, "public file served");
            MuxAssert.AreEqual("no-cache", theme.CacheControl, "unfingerprinted files revalidate");

            DashboardAsset icon = assets.Resolve("/icon-green.png", null);
            MuxAssert.AreEqual("image/png", icon.ContentType, "image content type");
            MuxAssert.AreEqual("application/octet-stream", DashboardAssets.ContentTypeFor("data.bin"), "unknown extension");
            return Task.CompletedTask;
        }

        private static Task SpaFallbackAsync(CancellationToken ct)
        {
            DashboardAssets assets = Sample();
            foreach (string route in new string[] { "/endpoints", "/settings/cloud", "/requests/", "/chat%3Fsession" })
            {
                DashboardAsset page = assets.Resolve(route, string.Empty);
                MuxAssert.AreEqual(200, page.StatusCode, route + " answered");
                MuxAssert.AreEqual("no-store", page.CacheControl, route + " is the application page");
                MuxAssert.Contains("<div id=\"root\">", Text(page), route + " body");
            }

            return Task.CompletedTask;
        }

        private static Task UnknownAsset404Async(CancellationToken ct)
        {
            DashboardAssets assets = Sample();
            foreach (string path in new string[] { "/assets/index-missing.js", "/assets/chunk", "/missing.png", "/endpoints/export.json", "/../index.html", "/assets/..%2Findex.html" })
            {
                DashboardAsset missing = assets.Resolve(path, null);
                MuxAssert.AreEqual(404, missing.StatusCode, path + " is not found");
                MuxAssert.AreEqual(0, missing.Content.Length, path + " has no body");
            }

            return Task.CompletedTask;
        }

        private static Task EmbeddedBuildAsync(CancellationToken ct)
        {
            DashboardAssets embedded = DashboardAssets.Embedded;
            MuxAssert.IsTrue(embedded.IsBuilt, "Mux.Server embeds the dashboard (run npm ci in dashboard/ before building)");
            List<string> referenced = ReferencedAssets(embedded);
            MuxAssert.IsTrue(referenced.Any(p => p.StartsWith("/assets/", StringComparison.Ordinal) && p.EndsWith(".js", StringComparison.Ordinal)), "the page loads a fingerprinted script");
            MuxAssert.IsTrue(referenced.Any(p => p.EndsWith(".css", StringComparison.Ordinal)), "the page loads a stylesheet");
            foreach (string path in referenced)
            {
                DashboardAsset asset = embedded.Resolve(path, null);
                MuxAssert.AreEqual(200, asset.StatusCode, path + " is embedded");
                MuxAssert.IsTrue(asset.Content.Length > 0, path + " is not empty");
            }

            return Task.CompletedTask;
        }

        private static async Task ServedOverHttpAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            using (HttpResponseMessage root = await f.SendAsync(HttpMethod.Get, "/", null, null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(302, (int)root.StatusCode, "/ redirects");
                MuxAssert.AreEqual("/dashboard/", root.Headers.Location?.OriginalString, "to the dashboard");
            }

            Dictionary<string, string> relay = new Dictionary<string, string> { ["X-Mux-Relay"] = "cloud", ["X-Mux-Base-Path"] = "/m/mch_test" };
            using (HttpResponseMessage root = await f.SendAsync(HttpMethod.Get, "/", Key, null, relay, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual("/m/mch_test/dashboard/", root.Headers.Location?.OriginalString, "a relayed redirect stays under the machine prefix");
            }

            string script = string.Empty;
            foreach (string path in new string[] { "/dashboard", "/dashboard/", "/dashboard/endpoints?x=1", "/dashboard/settings/cloud" })
            {
                using HttpResponseMessage page = await f.SendAsync(HttpMethod.Get, path, null, null, null, ct).ConfigureAwait(false);
                string html = await page.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual(200, (int)page.StatusCode, path + " served without signing in");
                MuxAssert.AreEqual("text/html", page.Content.Headers.ContentType?.MediaType, path + " is html");
                MuxAssert.IsTrue(page.Headers.CacheControl?.NoStore == true, path + " is not cached");
                MuxAssert.Contains("<base href=\"/dashboard/\" />", html, path + " base");
                Match match = Regex.Match(html, "src=\"\\./(assets/[^\"]+\\.js)\"");
                if (match.Success) script = match.Groups[1].Value;
            }

            using (HttpResponseMessage relayed = await f.SendAsync(HttpMethod.Get, "/dashboard/chat", Key, null, relay, ct).ConfigureAwait(false))
            {
                MuxAssert.Contains("content=\"/m/mch_test\"", await relayed.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "relayed page carries the base path");
            }

            MuxAssert.IsTrue(script.Length > 0, "the page references its script");
            using (HttpResponseMessage asset = await f.SendAsync(HttpMethod.Get, "/dashboard/" + script, null, null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(200, (int)asset.StatusCode, "script served");
                MuxAssert.AreEqual("text/javascript", asset.Content.Headers.ContentType?.MediaType, "script content type");
                MuxAssert.Contains("immutable", asset.Headers.CacheControl?.ToString(), "script immutable");
                MuxAssert.AreEqual("nosniff", asset.Headers.TryGetValues("X-Content-Type-Options", out IEnumerable<string>? sniff) ? sniff.First() : null, "nosniff");
            }

            using (HttpResponseMessage missing = await f.SendAsync(HttpMethod.Get, "/dashboard/assets/missing-000.js", null, null, null, ct).ConfigureAwait(false))
            {
                MuxAssert.AreEqual(404, (int)missing.StatusCode, "unknown asset is 404");
                MuxAssert.Contains("\"code\":\"NotFound\"", await missing.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "as an ErrorResponse");
            }
        }

        #endregion
    }
}
