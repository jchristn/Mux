namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Plugins;

    /// <summary>
    /// Reads and writes the whole plugin configuration (<c>hooks.json</c>): event hooks and custom commands, through
    /// <see cref="HookStore"/> and <see cref="CustomCommandStore"/>, so every write holds <c>hooks.lock</c> and every
    /// record keeps its id. Change single hooks or commands through <see cref="HookMutations"/> and
    /// <see cref="CustomCommandMutations"/>.
    /// <para>Thread safety: safe to use concurrently. A whole-configuration save writes the hooks and then the
    /// commands, each under the lock.</para>
    /// </summary>
    public sealed class PluginConfigStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "hooks.json";

        /// <summary>The full path of the file.</summary>
        public string FilePath => PathOf(FileName);

        /// <summary>The store for the hooks array.</summary>
        public HookStore Hooks { get; }

        /// <summary>The store for the commands array.</summary>
        public CustomCommandStore Commands { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PluginConfigStore(string configDirectory) : base(configDirectory)
        {
            Hooks = new HookStore(configDirectory);
            Commands = new CustomCommandStore(configDirectory);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the plugin configuration.
        /// </summary>
        /// <returns>The configuration; empty when the file is missing, unreadable, or not valid JSON.</returns>
        public PluginConfig Load()
        {
            return new PluginConfig { Hooks = Hooks.Load(), Commands = Commands.Load() };
        }

        /// <summary>
        /// Load the plugin configuration.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The configuration; empty when the file is missing, unreadable, or not valid JSON.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<PluginConfig> LoadAsync(CancellationToken token)
        {
            List<HookDefinition> hooks = await Hooks.LoadAsync(token).ConfigureAwait(false);
            List<CustomCommandDefinition> commands = await Commands.LoadAsync(token).ConfigureAwait(false);
            return new PluginConfig { Hooks = hooks, Commands = commands };
        }

        /// <summary>
        /// Replace the plugin configuration. Records without ids keep the ids their names have on disk.
        /// </summary>
        /// <param name="config">The configuration to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(PluginConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            Hooks.Save(config.Hooks);
            Commands.Save(config.Commands);
        }

        /// <summary>
        /// Replace the plugin configuration (see <see cref="Save"/>).
        /// </summary>
        /// <param name="config">The configuration to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task SaveAsync(PluginConfig config, CancellationToken token)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            await Hooks.SaveAsync(config.Hooks, token).ConfigureAwait(false);
            await Commands.SaveAsync(config.Commands, token).ConfigureAwait(false);
        }

        #endregion
    }
}
