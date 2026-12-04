namespace Mux.Server.Dashboard
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Reflection;
    using System.Text;

    /// <summary>
    /// Serves the React dashboard (<c>dashboard/</c> at the repository root) that the build embeds in this assembly as
    /// resources named <see cref="ResourcePrefix"/> plus the file's path under <c>dashboard/dist</c>. Requests under
    /// <c>/dashboard/</c> resolve to a file by path; any other path without a file extension is a client-side route and
    /// gets the application page, into which the relay base path and a matching <c>&lt;base href&gt;</c> are written so
    /// one build works directly and behind the Mux Cloud relay (<c>/m/{machineId}/dashboard</c>).
    /// <para>Thread safety: immutable after construction; safe to call concurrently.</para>
    /// </summary>
    public sealed class DashboardAssets
    {
        #region Public-Members

        /// <summary>
        /// The manifest resource name prefix of embedded dashboard files: <c>Mux.Server.Dashboard/</c>.
        /// </summary>
        public const string ResourcePrefix = "Mux.Server.Dashboard/";

        /// <summary>
        /// The application page's file name.
        /// </summary>
        public const string IndexFile = "index.html";

        /// <summary>
        /// The placeholder in the built page that receives the relay base path.
        /// </summary>
        public const string BasePathMarker = "<meta name=\"mux-base-path\" content=\"\" />";

        /// <summary>
        /// Cache policy for fingerprinted files under <c>assets/</c>.
        /// </summary>
        public const string ImmutableCache = "public, max-age=31536000, immutable";

        /// <summary>
        /// Whether the dashboard was built into this assembly. False when the build ran without the dashboard
        /// (<c>npm ci</c> never ran in <c>dashboard/</c>); the page then explains how to build it.
        /// </summary>
        public bool IsBuilt
        {
            get { return _Files.ContainsKey(IndexFile); }
        }

        /// <summary>
        /// The number of files available. Zero when the dashboard was not built.
        /// </summary>
        public int Count
        {
            get { return _Files.Count; }
        }

        #endregion

        #region Private-Members

        private static readonly Lazy<DashboardAssets> _Embedded = new Lazy<DashboardAssets>(() => FromAssembly(typeof(DashboardAssets).Assembly));

        private static readonly Dictionary<string, string> _ContentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".html", "text/html; charset=utf-8" },
            { ".js", "text/javascript; charset=utf-8" },
            { ".mjs", "text/javascript; charset=utf-8" },
            { ".css", "text/css; charset=utf-8" },
            { ".json", "application/json; charset=utf-8" },
            { ".map", "application/json; charset=utf-8" },
            { ".txt", "text/plain; charset=utf-8" },
            { ".svg", "image/svg+xml" },
            { ".png", "image/png" },
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".gif", "image/gif" },
            { ".webp", "image/webp" },
            { ".ico", "image/x-icon" },
            { ".woff", "font/woff" },
            { ".woff2", "font/woff2" },
            { ".ttf", "font/ttf" },
            { ".wasm", "application/wasm" },
        };

        private readonly Dictionary<string, byte[]> _Files;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a set of files.
        /// </summary>
        /// <param name="files">File contents keyed by path relative to the dashboard root, with <c>/</c> separators
        /// (for example <c>index.html</c> or <c>assets/index-abc123.js</c>). Leading slashes are ignored.</param>
        /// <exception cref="ArgumentNullException"><paramref name="files"/> is null.</exception>
        public DashboardAssets(IReadOnlyDictionary<string, byte[]> files)
        {
            if (files == null) throw new ArgumentNullException(nameof(files));
            _Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> file in files)
            {
                if (file.Value == null) continue;
                _Files[Normalize(file.Key)] = file.Value;
            }
        }

        /// <summary>
        /// The dashboard embedded in this assembly, read once on first use.
        /// </summary>
        public static DashboardAssets Embedded
        {
            get { return _Embedded.Value; }
        }

        /// <summary>
        /// Read every resource of an assembly whose name starts with <see cref="ResourcePrefix"/>.
        /// </summary>
        /// <param name="assembly">The assembly to read.</param>
        /// <returns>The assets; empty when the assembly carries none.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="assembly"/> is null.</exception>
        public static DashboardAssets FromAssembly(Assembly assembly)
        {
            if (assembly == null) throw new ArgumentNullException(nameof(assembly));
            Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;
                using Stream? stream = assembly.GetManifestResourceStream(name);
                if (stream == null) continue;
                using MemoryStream memory = new MemoryStream();
                stream.CopyTo(memory);
                files[name.Substring(ResourcePrefix.Length)] = memory.ToArray();
            }

            return new DashboardAssets(files);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Resolve a request under the dashboard.
        /// </summary>
        /// <param name="relativePath">The request path after <c>/dashboard</c>, for example <c>/</c>,
        /// <c>/endpoints</c>, or <c>/assets/index-abc.js</c>. Null or empty means the application page. The query
        /// string must already be removed.</param>
        /// <param name="basePath">The relay base path (for example <c>/m/mch_abc</c>), or empty for a direct page.
        /// Values that are not a safe path are treated as empty (<see cref="RelayContext.SanitizeBasePath"/>).</param>
        /// <returns>The response to send.</returns>
        public DashboardAsset Resolve(string? relativePath, string? basePath)
        {
            string path = Normalize(Uri.UnescapeDataString(relativePath ?? string.Empty));
            if (path.Length == 0 || path == IndexFile) return Index(basePath);
            if (path.Contains("..", StringComparison.Ordinal)) return NotFound();

            if (_Files.TryGetValue(path, out byte[]? content))
            {
                string cache = path.StartsWith("assets/", StringComparison.Ordinal) ? ImmutableCache : "no-cache";
                return new DashboardAsset(200, content, ContentTypeFor(path), cache);
            }

            // A path whose last segment has an extension names a file; anything else is a client-side route.
            string last = path.Substring(path.LastIndexOf('/') + 1);
            if (last.Contains('.', StringComparison.Ordinal) || path.StartsWith("assets/", StringComparison.Ordinal)) return NotFound();
            return Index(basePath);
        }

        /// <summary>
        /// The content type for a file name by extension; <c>application/octet-stream</c> when unknown.
        /// </summary>
        /// <param name="path">A file name or path.</param>
        /// <returns>The content type header value.</returns>
        public static string ContentTypeFor(string path)
        {
            string extension = Path.GetExtension(path ?? string.Empty);
            return _ContentTypes.TryGetValue(extension, out string? type) ? type : "application/octet-stream";
        }

        #endregion

        #region Private-Methods

        private DashboardAsset Index(string? basePath)
        {
            string safe = RelayContext.SanitizeBasePath(basePath);
            string html = _Files.TryGetValue(IndexFile, out byte[]? content) ? Encoding.UTF8.GetString(content) : NotBuiltPage();
            string encoded = WebUtility.HtmlEncode(safe);
            html = html.Replace(BasePathMarker, "<meta name=\"mux-base-path\" content=\"" + encoded + "\" />", StringComparison.Ordinal);
            int head = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
            if (head >= 0) html = html.Insert(head + "<head>".Length, "\n    <base href=\"" + encoded + "/dashboard/\" />");
            return new DashboardAsset(200, Encoding.UTF8.GetBytes(html), _ContentTypes[".html"], "no-store");
        }

        private static DashboardAsset NotFound()
        {
            return new DashboardAsset(404, Array.Empty<byte>(), _ContentTypes[".txt"], "no-store");
        }

        private static string Normalize(string path)
        {
            return (path ?? string.Empty).Replace('\\', '/').TrimStart('/');
        }

        private static string NotBuiltPage()
        {
            // Shown only by a build made without Node (no dashboard/node_modules); English, like the server's console text.
            return "<!doctype html>\n<html lang=\"en\">\n  <head>\n    <meta charset=\"UTF-8\" />\n    " + BasePathMarker
                + "\n    <title>mux</title>\n  </head>\n  <body>\n    <h1>The mux dashboard is not built</h1>\n"
                + "    <p>This copy of mux was built without its web dashboard. Run <code>npm ci</code> in <code>dashboard/</code>, then build mux again.</p>\n"
                + "    <p>The REST API is available at <code>/v3.0/api</code>; see <code>/swagger</code>.</p>\n  </body>\n</html>\n";
        }

        #endregion
    }
}
