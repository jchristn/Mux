namespace Test.Shared.Support
{
    using System;
    using System.IO;

    /// <summary>
    /// Locates the Mux repository checkout that the running tests were built from, for suites that read repository
    /// files (version manifests, docs, source guardrails).
    /// <para>Thread safety: stateless apart from a cached path; safe to call concurrently.</para>
    /// </summary>
    public static class RepositoryRoot
    {
        private static readonly Lazy<string> _Path = new Lazy<string>(Find);

        /// <summary>
        /// Absolute path of the repository root, the directory that holds <c>src/Mux.sln</c>.
        /// </summary>
        /// <exception cref="DirectoryNotFoundException">No ancestor of the test binaries holds <c>src/Mux.sln</c>.</exception>
        public static string Path
        {
            get { return _Path.Value; }
        }

        /// <summary>
        /// Combine a repository-relative path, written with forward slashes, into an absolute path.
        /// </summary>
        /// <param name="relativePath">Path below the repository root.</param>
        /// <returns>Absolute path. The file need not exist.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="relativePath"/> is null.</exception>
        public static string Combine(string relativePath)
        {
            ArgumentNullException.ThrowIfNull(relativePath);
            string result = Path;
            foreach (string part in relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                result = System.IO.Path.Combine(result, part);
            }

            return result;
        }

        /// <summary>
        /// Read a repository file as text.
        /// </summary>
        /// <param name="relativePath">Path below the repository root, with forward slashes.</param>
        /// <returns>File contents.</returns>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        public static string ReadText(string relativePath)
        {
            string path = Combine(relativePath);
            if (!File.Exists(path)) throw new FileNotFoundException("Repository file " + relativePath + " was not found under " + Path + ".", path);
            return File.ReadAllText(path);
        }

        private static string Find()
        {
            foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                for (DirectoryInfo? dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    if (File.Exists(System.IO.Path.Combine(dir.FullName, "src", "Mux.sln"))) return dir.FullName;
                }
            }

            throw new DirectoryNotFoundException("No ancestor of " + AppContext.BaseDirectory + " contains src/Mux.sln; run the tests from a repository checkout.");
        }
    }
}
