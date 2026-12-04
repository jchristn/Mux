namespace Mux.Core.Settings
{
    using System;
    using Mux.Core.Enums;

    /// <summary>
    /// One configuration file that <see cref="ConfigFileWatcher"/> saw change on disk. Carries the file name, the
    /// configuration section it holds, and the kind of change, never file content, so it can be sent to any client as
    /// is.
    /// <para>Thread safety: not thread safe; treat an instance as read-only once raised.</para>
    /// </summary>
    public sealed class ConfigChangedEventArgs : EventArgs
    {
        #region Public-Members

        /// <summary>
        /// The section the file holds (see <see cref="ConfigFileWatcher.SectionOf"/>), for example <c>settings</c>,
        /// <c>mcpServers</c>, or <c>prompts</c>. Never null.
        /// </summary>
        public string Section { get; set; } = string.Empty;

        /// <summary>The file name inside the configuration directory, for example <c>mcp-servers.json</c>. Never null.</summary>
        public string FileName { get; set; } = string.Empty;

        /// <summary>
        /// What happened to the file: <see cref="ConfigFileChangeKindEnum.Changed"/> (created or written) or
        /// <see cref="ConfigFileChangeKindEnum.Removed"/>. The watcher does not parse the file.
        /// </summary>
        public ConfigFileChangeKindEnum Change { get; set; } = ConfigFileChangeKindEnum.Changed;

        #endregion
    }
}
