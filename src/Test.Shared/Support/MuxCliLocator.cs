namespace Test.Shared.Support
{
    using System;
    using System.IO;

    /// <summary>
    /// Finds the built <c>Mux.Cli.dll</c> so a test can run the real <c>mux</c> command line in a child process.
    /// </summary>
    public static class MuxCliLocator
    {
        #region Public-Methods

        /// <summary>
        /// Walks up from the test's base directory to the first <c>Mux.Cli/bin/{Debug|Release}/netN.0/Mux.Cli.dll</c>
        /// built for the running framework.
        /// </summary>
        /// <returns>The full path, or null when no build is found.</returns>
        public static string? FindCliDll()
        {
            string framework = "net" + Environment.Version.Major + ".0";
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                foreach (string configuration in new[] { "Debug", "Release" })
                {
                    string candidate = Path.Combine(dir.FullName, "Mux.Cli", "bin", configuration, framework, "Mux.Cli.dll");
                    if (File.Exists(candidate)) return candidate;
                }

                dir = dir.Parent;
            }

            return null;
        }

        #endregion
    }
}
