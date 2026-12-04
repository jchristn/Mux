namespace Mux.Core.Settings
{
    using System;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Plugins;

    /// <summary>
    /// The way to change custom slash commands (the <c>commands</c> array of <c>hooks.json</c>): add, replace, and
    /// delete by id, each one locked load-modify-save of the file as it is now (see
    /// <see cref="ConfigRecordMutations{TDocument, TRecord}"/>).
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    public sealed class CustomCommandMutations : ConfigRecordMutations<PluginConfig, CustomCommandDefinition>
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a store.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public CustomCommandMutations(CustomCommandStore store, EndpointChangeOriginEnum origin) : base(store, origin)
        {
        }

        /// <summary>
        /// Instantiate over the custom commands in a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public CustomCommandMutations(string configDirectory, EndpointChangeOriginEnum origin) : base(new CustomCommandStore(configDirectory), origin)
        {
        }

        #endregion
    }
}
