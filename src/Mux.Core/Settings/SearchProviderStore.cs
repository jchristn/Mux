namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Models;

    /// <summary>
    /// Reads and writes the web search providers, which live in <c>settings.json</c> under
    /// <c>externalSearch.providers</c>, under <c>settings.lock</c> (the lock <see cref="SettingsStore"/> takes for its
    /// writes too). Every provider gets an <c>srp_</c> id. The document is read as stored, without environment
    /// overrides, and normalized like every settings save, so the rest of <c>settings.json</c> is kept. Change
    /// providers through <see cref="SearchProviderMutations"/>.
    /// <para>Thread safety: see <see cref="ConfigRecordStore{TDocument, TRecord}"/>.</para>
    /// </summary>
    public sealed class SearchProviderStore : ConfigRecordStore<MuxSettings, ExternalSearchProviderConfig>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = SettingsStore.FileName;

        /// <inheritdoc/>
        public override string IdPrefix => Constants.SearchProviderIdPrefix;

        /// <inheritdoc/>
        public override string RecordKind => "search provider";

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the settings change";

        /// <inheritdoc/>
        protected override IReadOnlyList<string> RecordsPath => _RecordsPath;

        #endregion

        #region Private-Members

        private static readonly string[] _RecordsPath = new string[] { "externalSearch", "providers" };

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public SearchProviderStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override List<ExternalSearchProviderConfig>? GetRecords(MuxSettings document)
        {
            return document.ExternalSearch.Providers;
        }

        /// <inheritdoc/>
        protected override void SetRecords(MuxSettings document, List<ExternalSearchProviderConfig> records)
        {
            document.ExternalSearch.Providers = records;
        }

        /// <inheritdoc/>
        protected override MuxSettings NormalizeDocument(MuxSettings document)
        {
            return base.NormalizeDocument(SettingsNormalizer.Normalize(document));
        }

        #endregion
    }
}
