namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.McpImport;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// A throwaway machine for MCP import tests: a fake home directory (with an application-data folder laid out like
    /// macOS, Windows, or Linux), a project directory, and a mux configuration directory, all under one temporary root.
    /// Nothing reads the real home of the user running the tests. Dispose to delete the root.
    /// </summary>
    public sealed class McpImportFixture : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// The temporary root.
        /// </summary>
        public string Root { get; }

        /// <summary>
        /// The fake home directory.
        /// </summary>
        public string Home { get; }

        /// <summary>
        /// The fake project directory.
        /// </summary>
        public string Project { get; }

        /// <summary>
        /// The mux configuration directory.
        /// </summary>
        public string ConfigDirectory { get; }

        /// <summary>
        /// The platform whose path layout the fixture uses.
        /// </summary>
        public McpImportPlatformEnum Platform { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Create the fixture.
        /// </summary>
        /// <param name="platform">The path layout. Default macOS.</param>
        /// <param name="configDirectory">An existing mux configuration directory to use, or null for one under the root.</param>
        public McpImportFixture(McpImportPlatformEnum platform = McpImportPlatformEnum.MacOS, string? configDirectory = null)
        {
            Platform = platform;
            Root = Path.Combine(Path.GetTempPath(), "mux-mcpimport-" + Guid.NewGuid().ToString("N"));
            Home = Path.Combine(Root, "home");
            Project = Path.Combine(Root, "project");
            ConfigDirectory = configDirectory ?? Path.Combine(Root, "config");
            Directory.CreateDirectory(Home);
            Directory.CreateDirectory(Project);
            Directory.CreateDirectory(ConfigDirectory);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The environment of the fake machine.
        /// </summary>
        /// <param name="withProject">True to include the project directory.</param>
        /// <returns>The environment.</returns>
        public McpImportEnvironment Environment(bool withProject = false)
        {
            return new McpImportEnvironment(Platform, Home, null, null, withProject ? Project : null);
        }

        /// <summary>
        /// An environment factory for the CLI and REST hooks: the project directory is honored as given.
        /// </summary>
        /// <returns>The factory.</returns>
        public Func<string?, McpImportEnvironment> Factory()
        {
            return (string? project) => new McpImportEnvironment(Platform, Home, null, null, project);
        }

        /// <summary>
        /// The service over the fake machine.
        /// </summary>
        /// <param name="withProject">True to include the project directory.</param>
        /// <returns>The service.</returns>
        public McpImportService Service(bool withProject = false)
        {
            return new McpImportService(ConfigDirectory, Environment(withProject));
        }

        /// <summary>
        /// Write a file under the fake home.
        /// </summary>
        /// <param name="relative">The path under the home, with forward slashes.</param>
        /// <param name="content">The content.</param>
        /// <returns>The absolute path.</returns>
        public string WriteHome(string relative, string content)
        {
            return Write(Home, relative, content);
        }

        /// <summary>
        /// Write a file under the fake application-data directory of the fixture's platform.
        /// </summary>
        /// <param name="relative">The path under application data, with forward slashes.</param>
        /// <param name="content">The content.</param>
        /// <returns>The absolute path.</returns>
        public string WriteAppData(string relative, string content)
        {
            return Write(Environment().AppDataDirectory, relative, content);
        }

        /// <summary>
        /// Write a file under the fake project directory.
        /// </summary>
        /// <param name="relative">The path under the project, with forward slashes.</param>
        /// <param name="content">The content.</param>
        /// <returns>The absolute path.</returns>
        public string WriteProject(string relative, string content)
        {
            return Write(Project, relative, content);
        }

        /// <summary>
        /// Save MCP servers into the fixture's mux configuration.
        /// </summary>
        /// <param name="servers">The servers.</param>
        public void Seed(params McpServerConfig[] servers)
        {
            using (SettingsLoader.PushConfigDirectoryOverride(ConfigDirectory))
            {
                SettingsLoader.SaveMcpServers(new List<McpServerConfig>(servers));
            }
        }

        /// <summary>
        /// The MCP servers in the fixture's mux configuration.
        /// </summary>
        /// <returns>The servers.</returns>
        public List<McpServerConfig> Servers()
        {
            using (SettingsLoader.PushConfigDirectoryOverride(ConfigDirectory))
            {
                return SettingsLoader.LoadMcpServers();
            }
        }

        /// <summary>
        /// One server by name, or null.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <returns>The server, or null.</returns>
        public McpServerConfig? Server(string name)
        {
            return Servers().Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Scan the fake machine.
        /// </summary>
        /// <param name="withProject">True to include the project directory.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The scan.</returns>
        public Task<McpImportScanResult> ScanAsync(bool withProject, CancellationToken token)
        {
            return Service(withProject).ScanAsync(token);
        }

        /// <summary>
        /// The text of the remembered-answers file, or null when it does not exist.
        /// </summary>
        /// <returns>The text, or null.</returns>
        public string? ConsentText()
        {
            string path = Path.Combine(ConfigDirectory, McpImportConsentStore.FileName);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        /// <summary>
        /// Delete the temporary root.
        /// </summary>
        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        #endregion

        #region Private-Methods

        private static string Write(string root, string relative, string content)
        {
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }

        #endregion
    }
}
