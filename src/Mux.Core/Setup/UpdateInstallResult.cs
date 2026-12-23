namespace Mux.Core.Setup
{
    /// <summary>
    /// The outcome of <see cref="UpdateService.InstallAsync"/>.
    /// <para>Thread safety: not thread-safe while being built; read-only use is safe.</para>
    /// </summary>
    public class UpdateInstallResult
    {
        #region Public-Members

        /// <summary>The version that was running. Never null.</summary>
        public string PreviousVersion { get; set; } = string.Empty;

        /// <summary>The version now installed (the same as <see cref="PreviousVersion"/> when nothing changed). Never null.</summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>True when a new version was installed; false when the install was already current.</summary>
        public bool Changed { get; set; } = false;

        /// <summary>The installed executable. Never null; empty when nothing changed.</summary>
        public string ExecutablePath { get; set; } = string.Empty;

        /// <summary>The SHA-256 of the installed archive, checked against the signed list. Never null; empty when nothing changed.</summary>
        public string ArchiveSha256 { get; set; } = string.Empty;

        /// <summary>The key id that signed the release. Never null; empty when nothing changed.</summary>
        public string SignedByKeyId { get; set; } = string.Empty;

        #endregion
    }
}
