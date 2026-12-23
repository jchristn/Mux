namespace Mux.Core.Setup
{
    using System;
    using System.IO;

    /// <summary>
    /// Points the <c>mux</c> command link at a new version on macOS and Linux in one rename, so a shell never sees a
    /// missing command, exactly as <c>install.sh</c> does.
    /// <para>Thread safety: not thread-safe; one update at a time.</para>
    /// </summary>
    public static class CommandLinkSwitcher
    {
        #region Public-Methods

        /// <summary>
        /// Throw when <paramref name="linkPath"/> holds a regular file, which mux never replaces.
        /// </summary>
        /// <param name="linkPath">The command path. Required.</param>
        /// <exception cref="InvalidOperationException">A regular file (not a link) is at <paramref name="linkPath"/>.</exception>
        public static void EnsureReplaceable(string linkPath)
        {
            ArgumentNullException.ThrowIfNull(linkPath);
            FileInfo existing = new FileInfo(linkPath);
            if (existing.Exists && existing.LinkTarget == null)
            {
                throw new InvalidOperationException(linkPath + " is a file, not the link the installer made; mux will not replace it. Remove it, or install again with the one-line installer.");
            }
        }

        /// <summary>
        /// Make <paramref name="linkPath"/> a symlink to <paramref name="target"/>.
        /// </summary>
        /// <param name="linkPath">The command path, for example <c>~/.local/bin/mux</c>. Required.</param>
        /// <param name="target">The new executable. Required.</param>
        /// <exception cref="InvalidOperationException">A regular file (not a link) is at <paramref name="linkPath"/>.</exception>
        /// <exception cref="IOException">The link cannot be created or renamed.</exception>
        public static void Switch(string linkPath, string target)
        {
            ArgumentNullException.ThrowIfNull(linkPath);
            ArgumentNullException.ThrowIfNull(target);
            EnsureReplaceable(linkPath);
            string folder = Path.GetDirectoryName(linkPath) ?? ".";
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, ".mux-link-" + Guid.NewGuid().ToString("N"));
            File.CreateSymbolicLink(temp, target);
            try
            {
                File.Move(temp, linkPath, true);
            }
            catch
            {
                File.Delete(temp);
                throw;
            }
        }

        #endregion
    }
}
