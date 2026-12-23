namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Mux.Core.Enums;

    /// <summary>
    /// Watches the configuration files other than <c>endpoints.json</c> (which <see cref="Mux.Core.Endpoints.EndpointsFileWatcher"/>
    /// covers) and raises <see cref="Changed"/> once per file whenever one is created, written, or removed, whoever
    /// wrote it: a surface in this process, another process, or a hand edit. Uses the same native events, one-second
    /// poll fallback, and debounce (default 150 ms) as the endpoints watcher. Files are never read or written, so a
    /// write that leaves the content as it was may still raise an event; consumers reload, which is idempotent.
    /// <para>Thread safety: safe for concurrent use. <see cref="Changed"/> is raised on a timer thread, one event at a
    /// time; a UI consumer must marshal to its own thread. Handlers must not throw.</para>
    /// </summary>
    public sealed class ConfigFileWatcher : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// The files watched by default, each with its section name: <c>settings.json</c> (<c>settings</c>),
        /// <c>mcp-servers.json</c> (<c>mcpServers</c>), <c>prompts.json</c> and <c>system-prompt.md</c>
        /// (<c>prompts</c>), <c>subagents.json</c> (<c>subagents</c>), <c>hooks.json</c> (<c>hooks</c>, which also holds
        /// commands), <c>keybindings.json</c> (<c>keybindings</c>), <c>pricing.json</c> (<c>pricing</c>),
        /// <c>skills.json</c> (<c>skills</c>), and <c>routing.json</c> (<c>routing</c>). Never null.
        /// </summary>
        public static IReadOnlyDictionary<string, string> DefaultFiles => _DefaultFiles;

        /// <summary>The configuration directory watched.</summary>
        public string ConfigDirectory => _Files.Directory;

        #endregion

        #region Private-Members

        private static readonly Dictionary<string, string> _DefaultFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { SettingsStore.FileName, "settings" },
            { McpServerStore.FileName, "mcpServers" },
            { PromptStore.FileName, "prompts" },
            { PromptStore.SystemPromptFileName, "prompts" },
            { SubagentStore.FileName, "subagents" },
            { PluginConfigStore.FileName, "hooks" },
            { KeybindingStore.FileName, "keybindings" },
            { PricingStore.FileName, "pricing" },
            { SkillIndexStore.FileName, "skills" },
            { RoutingStore.FileName, "routing" }
        };

        private readonly ConfigFileSetWatcher _Files;

        #endregion

        #region Public-Events

        /// <summary>Raised once per configuration file that changed. Carries the file and section, never content.</summary>
        public event EventHandler<ConfigChangedEventArgs>? Changed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate a watcher over the <see cref="DefaultFiles"/> of a configuration directory. Call
        /// <see cref="Start"/> to begin.
        /// </summary>
        /// <param name="configDirectory">The configuration directory. It need not exist yet.</param>
        /// <param name="debounceMilliseconds">How long to collect a burst of file events before raising, in
        /// milliseconds. Clamped to 25 through 10,000. Default 150.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public ConfigFileWatcher(string configDirectory, int debounceMilliseconds = 150)
            : this(configDirectory, debounceMilliseconds, true, 1000)
        {
        }

        internal ConfigFileWatcher(string configDirectory, int debounceMilliseconds, bool useNativeWatcher, int pollMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("A configuration directory is required.", nameof(configDirectory));
            _Files = new ConfigFileSetWatcher(configDirectory, _DefaultFiles.Keys, debounceMilliseconds, useNativeWatcher, pollMilliseconds);
            _Files.FilesChanged += OnFilesChanged;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The section a configuration file holds.
        /// </summary>
        /// <param name="fileName">A file name (a path is reduced to its name).</param>
        /// <returns>The section from <see cref="DefaultFiles"/>, or the file name without its extension for any other file.</returns>
        public static string SectionOf(string fileName)
        {
            string name = Path.GetFileName(fileName ?? string.Empty);
            return _DefaultFiles.TryGetValue(name, out string? section) ? section : Path.GetFileNameWithoutExtension(name);
        }

        /// <summary>Begin watching. The files as they are now raise nothing. Calling it again has no effect.</summary>
        public void Start()
        {
            _Files.Start();
        }

        /// <summary>Stop watching and release resources. Safe to call more than once.</summary>
        public void Dispose()
        {
            _Files.Dispose();
        }

        #endregion

        #region Internal-Methods

        // Treats a file as changed now (tests).
        internal void Enqueue(string fileName)
        {
            _Files.Enqueue(fileName);
        }

        #endregion

        #region Private-Methods

        private void OnFilesChanged(List<string> names)
        {
            foreach (string name in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                bool exists;
                try { exists = File.Exists(Path.Combine(_Files.Directory, name)); }
                catch (Exception) { exists = true; }

                ConfigChangedEventArgs args = new ConfigChangedEventArgs
                {
                    Section = SectionOf(name),
                    FileName = _DefaultFiles.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) ?? name,
                    Change = exists ? ConfigFileChangeKindEnum.Changed : ConfigFileChangeKindEnum.Removed
                };

                try
                {
                    Changed?.Invoke(this, args);
                }
                catch (Exception)
                {
                    // A handler must never break the watcher.
                }
            }
        }

        #endregion
    }
}
