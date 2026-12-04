namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Reads and writes the model pricing table (<c>pricing.json</c>) used to derive usage cost, under
    /// <c>pricing.lock</c>. Each entry is keyed (and identified) by model name, compared case-insensitively. When the
    /// file is missing or unreadable the curated defaults apply, so cost is always computable; a file that does not
    /// parse is never overwritten. Change entries through <see cref="PricingMutations"/>.
    /// <para>Thread safety: see <see cref="ConfigMapStore{TDocument, TValue}"/>.</para>
    /// </summary>
    public sealed class PricingStore : ConfigMapStore<PricingTable, ModelPricing>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "pricing.json";

        /// <inheritdoc/>
        public override string EntryKind => "model price";

        /// <inheritdoc/>
        public override StringComparer KeyComparer => StringComparer.OrdinalIgnoreCase;

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the pricing change";

        /// <inheritdoc/>
        protected override bool TolerateUnreadableFile => true;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PricingStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the pricing table.
        /// </summary>
        /// <returns>The table, or the curated defaults when the file is missing, unreadable, or not valid JSON. Never null.</returns>
        public PricingTable Load()
        {
            try
            {
                return Complete(ReadDocument());
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return DefaultPricing.Build();
            }
        }

        /// <summary>
        /// Load the pricing table.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The table, or the curated defaults when the file is missing, unreadable, or not valid JSON. Never null.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<PricingTable> LoadAsync(CancellationToken token)
        {
            try
            {
                return Complete(await ReadDocumentAsync(token).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return DefaultPricing.Build();
            }
        }

        /// <summary>
        /// Replace the pricing table (version and every model) under the lock.
        /// </summary>
        /// <param name="table">The table to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="table"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(PricingTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            new PricingMutations(this, Enums.EndpointChangeOriginEnum.Local).ReplaceTable(table);
        }

        /// <summary>
        /// Replace the pricing table (see <see cref="Save"/>).
        /// </summary>
        /// <param name="table">The table to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="table"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(PricingTable table, CancellationToken token)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            return new PricingMutations(this, Enums.EndpointChangeOriginEnum.Local).ReplaceTableAsync(table, token);
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override PricingTable CreateDocument()
        {
            return DefaultPricing.Build();
        }

        /// <inheritdoc/>
        protected override Dictionary<string, ModelPricing>? GetEntries(PricingTable document)
        {
            return document.Models;
        }

        /// <inheritdoc/>
        protected override void SetEntries(PricingTable document, Dictionary<string, ModelPricing> entries)
        {
            document.Models = entries;
        }

        #endregion

        #region Private-Methods

        private PricingTable Complete(PricingTable table)
        {
            table.Models = EntriesOf(table);
            return table;
        }

        #endregion
    }
}
