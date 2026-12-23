namespace Mux.Core.Setup
{
    using System;
    using System.Runtime.InteropServices;

    /// <summary>
    /// The release runtime identifier for this machine and the archive name for a version, matching what the
    /// one-line installers download.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class RuntimeIds
    {
        #region Public-Methods

        /// <summary>
        /// This process's runtime identifier: <c>win</c>, <c>osx</c>, or <c>linux</c>, then <c>x64</c> or <c>arm64</c>.
        /// </summary>
        /// <returns>The identifier, for example <c>osx-arm64</c>.</returns>
        public static string Current()
        {
            string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
            string arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            return os + "-" + arch;
        }

        /// <summary>
        /// The command archive's name for a version and runtime: <c>mux-{version}-{rid}.zip</c> on Windows and
        /// <c>mux-{version}-{rid}.tar.gz</c> elsewhere.
        /// </summary>
        /// <param name="version">The version. Required.</param>
        /// <param name="rid">The runtime identifier. Required.</param>
        /// <returns>The asset name.</returns>
        public static string ArchiveName(string version, string rid)
        {
            ArgumentNullException.ThrowIfNull(version);
            ArgumentNullException.ThrowIfNull(rid);
            string extension = rid.StartsWith("win-", StringComparison.Ordinal) ? ".zip" : ".tar.gz";
            return "mux-" + version + "-" + rid + extension;
        }

        #endregion
    }
}
