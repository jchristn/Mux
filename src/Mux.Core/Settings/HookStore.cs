namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Plugins;

    /// <summary>
    /// Reads and writes the lifecycle hooks in <c>hooks.json</c> (its <c>hooks</c> array) under <c>hooks.lock</c>, the
    /// lock <see cref="CustomCommandStore"/> shares for the <c>commands</c> array of the same file. Every hook gets a
    /// <c>hok_</c> id. Hook names are optional and need not be unique. A file that does not parse loads as empty but is
    /// never overwritten. Change hooks through <see cref="HookMutations"/>.
    /// <para>Thread safety: see <see cref="ConfigRecordStore{TDocument, TRecord}"/>.</para>
    /// </summary>
    public sealed class HookStore : ConfigRecordStore<PluginConfig, HookDefinition>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "hooks.json";

        /// <inheritdoc/>
        public override string IdPrefix => Constants.HookIdPrefix;

        /// <inheritdoc/>
        public override string RecordKind => "hook";

        /// <inheritdoc/>
        public override bool UniqueNames => false;

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the hook change";

        /// <inheritdoc/>
        protected override IReadOnlyList<string> RecordsPath => _RecordsPath;

        /// <inheritdoc/>
        protected override bool TolerateUnreadableFile => true;

        #endregion

        #region Private-Members

        private static readonly string[] _RecordsPath = new string[] { "hooks" };

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public HookStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override List<HookDefinition>? GetRecords(PluginConfig document)
        {
            return document.Hooks;
        }

        /// <inheritdoc/>
        protected override void SetRecords(PluginConfig document, List<HookDefinition> records)
        {
            document.Hooks = records;
        }

        #endregion
    }
}
