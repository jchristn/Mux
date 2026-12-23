namespace Mux.Core.Setup
{
    /// <summary>
    /// The detected install: how mux was installed, the executable, and, for one-line installs, the record and the
    /// folder versions are unpacked under.
    /// <para>Thread safety: not thread-safe while being built; read-only use is safe.</para>
    /// </summary>
    public class InstallInfo
    {
        #region Public-Members

        /// <summary>How mux was installed. Defaults to <see cref="InstallMethodEnum.Unknown"/>.</summary>
        public InstallMethodEnum Method { get; set; } = InstallMethodEnum.Unknown;

        /// <summary>The running executable, with symlinks resolved. Never null; empty when unknown.</summary>
        public string ExecutablePath { get; set; } = string.Empty;

        /// <summary>The one-line installer's record, or null for other installs.</summary>
        public InstallRecord? Record { get; set; } = null;

        /// <summary>The path of <see cref="Record"/>, or empty.</summary>
        public string RecordPath { get; set; } = string.Empty;

        /// <summary>The folder versions are unpacked under (<c>~/.mux/cli</c>, or the install folder on Windows), or empty.</summary>
        public string InstallRoot { get; set; } = string.Empty;

        /// <summary>True on Windows, where an update swaps files in place instead of switching a symlink.</summary>
        public bool IsWindows { get; set; } = false;

        /// <summary>True when mux may replace itself: a one-line install with its record.</summary>
        public bool CanSelfUpdate
        {
            get => Method == InstallMethodEnum.InstallScript && Record != null;
        }

        /// <summary>
        /// The command that updates this install when mux does not replace itself, for example <c>brew upgrade mux</c>,
        /// or null when the update is a download from the releases page.
        /// </summary>
        public string? UpdateCommand
        {
            get => InstallCommands.For(Method);
        }

        /// <summary>The stable lower-case name of <see cref="Method"/>, as REST and JSON output use it.</summary>
        public string MethodName
        {
            get => InstallCommands.Name(Method);
        }

        #endregion
    }
}
