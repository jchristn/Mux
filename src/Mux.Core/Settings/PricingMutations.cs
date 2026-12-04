namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Telemetry;

    /// <summary>
    /// The way to change the model pricing table (<c>pricing.json</c>), keyed by model name: set or remove one
    /// model's price, or replace the whole table, each one locked load-modify-save of the file as it is now (see
    /// <see cref="ConfigMapMutations{TDocument, TValue}"/>).
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    public sealed class PricingMutations : ConfigMapMutations<PricingTable, ModelPricing>
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a store.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public PricingMutations(PricingStore store, EndpointChangeOriginEnum origin) : base(store, origin)
        {
        }

        /// <summary>
        /// Instantiate over the model prices in a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PricingMutations(string configDirectory, EndpointChangeOriginEnum origin) : base(new PricingStore(configDirectory), origin)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Replace the whole table: its version and every model. Used by the whole-table route until P3.1 removes it.
        /// </summary>
        /// <param name="table">The table; not changed.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="table"/> is null.</exception>
        public ConfigChangeSet<Dictionary<string, ModelPricing>> ReplaceTable(PricingTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            string version = table.Version;
            Dictionary<string, ModelPricing> models = new Dictionary<string, ModelPricing>(table.Models, StringComparer.OrdinalIgnoreCase);
            return Run(ConfigChangeKindEnum.ReplaceAll, (document, map) => ReplaceIn(document, map, version, models));
        }

        /// <summary>
        /// Replace the whole table (see <see cref="ReplaceTable"/>).
        /// </summary>
        /// <param name="table">The table; not changed.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="table"/> is null.</exception>
        public Task<ConfigChangeSet<Dictionary<string, ModelPricing>>> ReplaceTableAsync(PricingTable table, CancellationToken token)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            string version = table.Version;
            Dictionary<string, ModelPricing> models = new Dictionary<string, ModelPricing>(table.Models, StringComparer.OrdinalIgnoreCase);
            return RunAsync(ConfigChangeKindEnum.ReplaceAll, (document, map) => ReplaceIn(document, map, version, models), token);
        }

        #endregion

        #region Private-Methods

        private static void ReplaceIn(PricingTable document, Dictionary<string, ModelPricing> map, string version, Dictionary<string, ModelPricing> models)
        {
            document.Version = version;
            map.Clear();
            foreach (KeyValuePair<string, ModelPricing> entry in models)
            {
                if (entry.Value != null) map[entry.Key] = entry.Value;
            }
        }

        #endregion
    }
}
