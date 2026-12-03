namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Reads and writes the model pricing table (<c>pricing.json</c>) used to derive usage cost. When the file is missing or unreadable the curated defaults apply, so cost is always computable.
    /// <para>Thread safety: see <see cref="ConfigStore"/>.</para>
    /// </summary>
    public sealed class PricingStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "pricing.json";

        /// <summary>The full path of the file.</summary>
        public string FilePath => PathOf(FileName);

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
                return Convert(ConfigJson.ReadFile<PricingTable>(FilePath));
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
                return Convert(await ConfigJson.ReadFileAsync<PricingTable>(FilePath, token).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return DefaultPricing.Build();
            }
        }

        /// <summary>
        /// Save the pricing table.
        /// </summary>
        /// <param name="table">The table to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="table"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(PricingTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            EnsureSeeded();
            ConfigJson.WriteFile(FilePath, table);
        }

        /// <summary>
        /// Save the pricing table.
        /// </summary>
        /// <param name="table">The table to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="table"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(PricingTable table, CancellationToken token)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            EnsureSeeded();
            return ConfigJson.WriteFileAsync(FilePath, table, token);
        }

        #endregion

        #region Private-Methods

        private static PricingTable Convert(PricingTable? table)
        {
            return table ?? DefaultPricing.Build();
        }

        #endregion
    }
}
