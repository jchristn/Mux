namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Plugins;

    /// <summary>
    /// Reads and writes the custom slash commands in <c>hooks.json</c> (its <c>commands</c> array) under
    /// <c>hooks.lock</c>, shared with <see cref="HookStore"/>. Every command gets a <c>cmd_</c> id; names are unique.
    /// A file that does not parse loads as empty but is never overwritten. Change commands through
    /// <see cref="CustomCommandMutations"/>.
    /// <para>Thread safety: see <see cref="ConfigRecordStore{TDocument, TRecord}"/>.</para>
    /// </summary>
    public sealed class CustomCommandStore : ConfigRecordStore<PluginConfig, CustomCommandDefinition>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "hooks.json";

        /// <inheritdoc/>
        public override string IdPrefix => Constants.CustomCommandIdPrefix;

        /// <inheritdoc/>
        public override string RecordKind => "custom command";

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the custom command change";

        /// <inheritdoc/>
        protected override IReadOnlyList<string> RecordsPath => _RecordsPath;

        /// <inheritdoc/>
        protected override bool TolerateUnreadableFile => true;

        #endregion

        #region Private-Members

        private static readonly string[] _RecordsPath = new string[] { "commands" };

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public CustomCommandStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override List<CustomCommandDefinition>? GetRecords(PluginConfig document)
        {
            return document.Commands;
        }

        /// <inheritdoc/>
        protected override void SetRecords(PluginConfig document, List<CustomCommandDefinition> records)
        {
            document.Commands = records;
        }

        #endregion
    }
}
