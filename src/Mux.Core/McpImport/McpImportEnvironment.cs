namespace Mux.Core.McpImport
{
    using System;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Threading;

    /// <summary>
    /// The directories an import scan looks in: the user's home, the platform's application-data root, and the
    /// project directory. Tests build one over a temporary directory so a scan never reads a real configuration.
    /// <para>Thread safety: immutable after construction.</para>
    /// </summary>
    public sealed class McpImportEnvironment
    {
        #region Public-Members

        /// <summary>
        /// The operating system whose paths to use.
        /// </summary>
        public McpImportPlatformEnum Platform { get; }

        /// <summary>
        /// The user's home directory. Never null or blank.
        /// </summary>
        public string HomeDirectory { get; }

        /// <summary>
        /// The application-data root: <c>%APPDATA%</c> on Windows, <c>~/Library/Application Support</c> on macOS, and
        /// <c>$XDG_CONFIG_HOME</c> (default <c>~/.config</c>) on Linux. Never null or blank.
        /// </summary>
        public string AppDataDirectory { get; }

        /// <summary>
        /// The Codex home (<c>$CODEX_HOME</c>, default <c>~/.codex</c>). Never null or blank.
        /// </summary>
        public string CodexHome { get; }

        /// <summary>
        /// The project directory whose checked-in files (<c>.mcp.json</c>, <c>.cursor/mcp.json</c>,
        /// <c>.vscode/mcp.json</c>, <c>.gemini/settings.json</c>) are offered, or null to skip project files.
        /// </summary>
        public string? ProjectDirectory { get; }

        #endregion

        #region Private-Members

        private static readonly AsyncLocal<Func<string?, McpImportEnvironment>?> _Override = new AsyncLocal<Func<string?, McpImportEnvironment>?>();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportEnvironment"/> class.
        /// </summary>
        /// <param name="platform">The operating system whose paths to use.</param>
        /// <param name="homeDirectory">The home directory. Must not be null or blank.</param>
        /// <param name="appDataDirectory">The application-data root, or null for the platform default under the home.</param>
        /// <param name="codexHome">The Codex home, or null for <c>~/.codex</c>.</param>
        /// <param name="projectDirectory">The project directory, or null to skip project files.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="homeDirectory"/> is null or blank.</exception>
        public McpImportEnvironment(McpImportPlatformEnum platform, string homeDirectory, string? appDataDirectory = null, string? codexHome = null, string? projectDirectory = null)
        {
            if (string.IsNullOrWhiteSpace(homeDirectory)) throw new ArgumentException("The home directory is required.", nameof(homeDirectory));
            Platform = platform;
            HomeDirectory = homeDirectory;
            AppDataDirectory = string.IsNullOrWhiteSpace(appDataDirectory) ? DefaultAppData(platform, homeDirectory) : appDataDirectory!;
            CodexHome = string.IsNullOrWhiteSpace(codexHome) ? Path.Combine(homeDirectory, ".codex") : codexHome!;
            ProjectDirectory = string.IsNullOrWhiteSpace(projectDirectory) ? null : projectDirectory;
        }

        /// <summary>
        /// The environment of the current process: its operating system, home, <c>APPDATA</c>, <c>XDG_CONFIG_HOME</c>,
        /// and <c>CODEX_HOME</c>.
        /// </summary>
        /// <param name="projectDirectory">The project directory, or null to skip project files.</param>
        /// <returns>The environment. Never null.</returns>
        public static McpImportEnvironment FromCurrentProcess(string? projectDirectory)
        {
            Func<string?, McpImportEnvironment>? injected = _Override.Value;
            if (injected != null) return injected(projectDirectory);
            McpImportPlatformEnum platform = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? McpImportPlatformEnum.Windows
                : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? McpImportPlatformEnum.MacOS : McpImportPlatformEnum.Linux;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(home)) home = Environment.GetEnvironmentVariable("HOME") ?? Directory.GetCurrentDirectory();
            string? appData = null;
            if (platform == McpImportPlatformEnum.Windows) appData = Environment.GetEnvironmentVariable("APPDATA");
            else if (platform == McpImportPlatformEnum.Linux) appData = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            return new McpImportEnvironment(platform, home, appData, Environment.GetEnvironmentVariable("CODEX_HOME"), projectDirectory);
        }

        #endregion

        #region Internal-Methods

        internal static IDisposable PushOverride(Func<string?, McpImportEnvironment>? factory)
        {
            Func<string?, McpImportEnvironment>? previous = _Override.Value;
            _Override.Value = factory;
            return new McpImportEnvironmentOverrideScope(previous);
        }

        internal static void RestoreOverride(Func<string?, McpImportEnvironment>? previous)
        {
            _Override.Value = previous;
        }

        #endregion

        #region Private-Methods

        private static string DefaultAppData(McpImportPlatformEnum platform, string home)
        {
            switch (platform)
            {
                case McpImportPlatformEnum.Windows: return Path.Combine(home, "AppData", "Roaming");
                case McpImportPlatformEnum.MacOS: return Path.Combine(home, "Library", "Application Support");
                default: return Path.Combine(home, ".config");
            }
        }

        #endregion
    }
}
