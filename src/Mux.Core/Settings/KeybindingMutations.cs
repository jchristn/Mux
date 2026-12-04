namespace Mux.Core.Settings
{
    using System;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;

    /// <summary>
    /// The way to change keybinding overrides (<c>keybindings.json</c>), keyed by command id: <c>Set</c> binds a
    /// chord (null unbinds the default chord), <c>Remove</c> resets the command to its default, each one locked
    /// load-modify-save of the file as it is now (see <see cref="ConfigMapMutations{TDocument, TValue}"/>).
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    public sealed class KeybindingMutations : ConfigMapMutations<KeybindingsFile, string?>
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a store.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public KeybindingMutations(KeybindingStore store, EndpointChangeOriginEnum origin) : base(store, origin)
        {
        }

        /// <summary>
        /// Instantiate over the keybinding overrides in a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public KeybindingMutations(string configDirectory, EndpointChangeOriginEnum origin) : base(new KeybindingStore(configDirectory), origin)
        {
        }

        #endregion
    }
}
