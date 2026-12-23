namespace Mux.Core.Setup
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Replaces the files of a Windows install folder with a new version while mux is running. Windows lets a running
    /// <c>mux.exe</c> (and loaded libraries) be renamed but not deleted, so each file being replaced or removed is
    /// renamed to <c>&lt;name&gt;.old-&lt;id&gt;</c> first and the new file moved in; the renamed copies are deleted now
    /// when nothing holds them, or by <see cref="CleanupLeftovers"/> on the next start. The same steps run on every
    /// platform, so they are tested everywhere.
    /// <para>Thread safety: not thread-safe; one update at a time.</para>
    /// </summary>
    public static class WindowsFileSwap
    {
        #region Public-Members

        /// <summary>The marker in the name of a file moved aside.</summary>
        public const string LeftoverMarker = ".old-";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Move every entry of <paramref name="staging"/> into <paramref name="installFolder"/>, moving aside what it
        /// replaces and any entry the new version no longer has, but keeping the files named in
        /// <paramref name="keep"/> (such as <c>install.json</c>).
        /// </summary>
        /// <param name="staging">The unpacked new version. Required.</param>
        /// <param name="installFolder">The install folder. Required.</param>
        /// <param name="keep">File names in the install folder to leave alone. Required.</param>
        /// <returns>How many entries were moved aside.</returns>
        /// <exception cref="IOException">An entry cannot be moved.</exception>
        public static int Apply(string staging, string installFolder, IReadOnlyCollection<string> keep)
        {
            ArgumentNullException.ThrowIfNull(staging);
            ArgumentNullException.ThrowIfNull(installFolder);
            ArgumentNullException.ThrowIfNull(keep);
            Directory.CreateDirectory(installFolder);
            HashSet<string> keepNames = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
            HashSet<string> incoming = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string entry in Directory.EnumerateFileSystemEntries(staging)) incoming.Add(Path.GetFileName(entry));

            string id = Guid.NewGuid().ToString("N");
            int movedAside = 0;
            foreach (string entry in Directory.EnumerateFileSystemEntries(installFolder))
            {
                string name = Path.GetFileName(entry);
                if (keepNames.Contains(name) || IsLeftover(name)) continue;
                if (Path.GetFullPath(entry).TrimEnd(Path.DirectorySeparatorChar) == Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar)) continue;
                Move(entry, entry + LeftoverMarker + id);
                movedAside++;
            }

            foreach (string name in incoming)
            {
                Move(Path.Combine(staging, name), Path.Combine(installFolder, name));
            }

            CleanupLeftovers(installFolder);
            return movedAside;
        }

        /// <summary>
        /// Delete the copies an earlier update moved aside. Copies still in use are left for next time.
        /// </summary>
        /// <param name="installFolder">The install folder. Required.</param>
        /// <returns>How many were deleted.</returns>
        public static int CleanupLeftovers(string installFolder)
        {
            ArgumentNullException.ThrowIfNull(installFolder);
            if (!Directory.Exists(installFolder)) return 0;
            int deleted = 0;
            foreach (string entry in Directory.EnumerateFileSystemEntries(installFolder))
            {
                if (!IsLeftover(Path.GetFileName(entry))) continue;
                try
                {
                    if (Directory.Exists(entry)) Directory.Delete(entry, true);
                    else File.Delete(entry);
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Still loaded by a running mux; the next start removes it.
                }
            }

            return deleted;
        }

        #endregion

        #region Private-Methods

        private static bool IsLeftover(string name)
        {
            return name.Contains(LeftoverMarker, StringComparison.OrdinalIgnoreCase);
        }

        private static void Move(string from, string to)
        {
            if (Directory.Exists(from)) Directory.Move(from, to);
            else File.Move(from, to);
        }

        #endregion
    }
}
