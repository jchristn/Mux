namespace Mux.Core.McpImport
{
    /// <summary>
    /// The operating system whose configuration paths an import scan uses.
    /// </summary>
    public enum McpImportPlatformEnum
    {
        /// <summary>
        /// macOS: application data under <c>~/Library/Application Support</c>.
        /// </summary>
        MacOS,

        /// <summary>
        /// Windows: application data under <c>%APPDATA%</c>.
        /// </summary>
        Windows,

        /// <summary>
        /// Linux and other Unix systems: application data under <c>$XDG_CONFIG_HOME</c> (default <c>~/.config</c>).
        /// </summary>
        Linux
    }
}
