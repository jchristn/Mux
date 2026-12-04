namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Subagents;

    /// <summary>
    /// Reads and writes the subagent definitions (<c>subagents.json</c>) under <c>subagents.lock</c>. Every definition
    /// gets a <c>sag_</c> id. A file that does not parse loads as empty (the agent runs without subagents) but is never
    /// overwritten. Change definitions through <see cref="SubagentMutations"/>.
    /// <para>Thread safety: see <see cref="ConfigRecordStore{TDocument, TRecord}"/>.</para>
    /// </summary>
    public sealed class SubagentStore : ConfigRecordStore<SubagentsFile, SubagentDefinition>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "subagents.json";

        /// <inheritdoc/>
        public override string IdPrefix => Constants.SubagentIdPrefix;

        /// <inheritdoc/>
        public override string RecordKind => "subagent";

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the subagent change";

        /// <inheritdoc/>
        protected override IReadOnlyList<string> RecordsPath => _RecordsPath;

        /// <inheritdoc/>
        protected override bool TolerateUnreadableFile => true;

        #endregion

        #region Private-Members

        private static readonly string[] _RecordsPath = new string[] { "subagents" };

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public SubagentStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override List<SubagentDefinition>? GetRecords(SubagentsFile document)
        {
            return document.Subagents;
        }

        /// <inheritdoc/>
        protected override void SetRecords(SubagentsFile document, List<SubagentDefinition> records)
        {
            document.Subagents = records;
        }

        /// <inheritdoc/>
        protected internal override SubagentDefinition CloneRecord(SubagentDefinition record)
        {
            return record.Clone();
        }

        #endregion
    }
}
