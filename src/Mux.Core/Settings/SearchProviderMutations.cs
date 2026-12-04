namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// The way to change web search providers (<c>externalSearch</c> in <c>settings.json</c>): add, replace, delete,
    /// and set the default provider by id, plus the search switches stored beside them, each one locked
    /// load-modify-save of the file as it is now (see <see cref="ConfigRecordMutations{TDocument, TRecord}"/>).
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    public sealed class SearchProviderMutations : ConfigRecordMutations<MuxSettings, ExternalSearchProviderConfig>
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a store.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public SearchProviderMutations(SearchProviderStore store, EndpointChangeOriginEnum origin) : base(store, origin)
        {
        }

        /// <summary>
        /// Instantiate over the web search providers in a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public SearchProviderMutations(string configDirectory, EndpointChangeOriginEnum origin) : base(new SearchProviderStore(configDirectory), origin)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Make one provider the default and clear the flag on the rest. A disabled provider cannot be the default;
        /// the settings normalizer then picks the first enabled one.
        /// </summary>
        /// <param name="id">The provider id.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ConfigRecordNotFoundException">No provider has <paramref name="id"/>.</exception>
        public ConfigChangeSet<List<ExternalSearchProviderConfig>> SetDefault(string id)
        {
            return Run(ConfigChangeKindEnum.SetDefault, (document, list) =>
            {
                int index = IndexOf(list, id, null);
                for (int i = 0; i < list.Count; i++) list[i].IsDefault = i == index;
            });
        }

        /// <summary>
        /// Replace the search switches and the whole provider list in one locked change, the list built from the
        /// providers on disk now (see <see cref="ConfigRecordMutations{TDocument, TRecord}.ReplaceAll"/>). Used by the
        /// whole-settings search route until P3.1 removes it.
        /// </summary>
        /// <param name="enabled">True to enable web search.</param>
        /// <param name="allowFallback">True to try the next provider when one fails.</param>
        /// <param name="build">Given copies of the current providers, returns the new list. Runs under the lock.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="build"/> is null.</exception>
        public ConfigChangeSet<List<ExternalSearchProviderConfig>> ReplaceSettings(bool enabled, bool allowFallback, Func<List<ExternalSearchProviderConfig>, List<ExternalSearchProviderConfig>> build)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            return Run(ConfigChangeKindEnum.ReplaceAll, (document, list) =>
            {
                document.ExternalSearch.Enabled = enabled;
                document.ExternalSearch.AllowFallback = allowFallback;
                List<ExternalSearchProviderConfig> built = build(list.ConvertAll(Store.CloneRecord)) ?? new List<ExternalSearchProviderConfig>();
                list.Clear();
                list.AddRange(built.FindAll(p => p != null));
            });
        }

        /// <summary>
        /// Set whether web search is enabled and whether it may fall back to the next provider, keeping the providers.
        /// </summary>
        /// <param name="enabled">True to enable web search.</param>
        /// <param name="allowFallback">True to try the next provider when one fails.</param>
        /// <returns>The change set (no ids; <see cref="ConfigChangeSet{TSaved}.Changed"/> tells whether the file changed).</returns>
        public ConfigChangeSet<List<ExternalSearchProviderConfig>> SetOptions(bool enabled, bool allowFallback)
        {
            return Run(ConfigChangeKindEnum.SetOptions, (document, list) =>
            {
                document.ExternalSearch.Enabled = enabled;
                document.ExternalSearch.AllowFallback = allowFallback;
            });
        }

        /// <summary>
        /// Change one or both search switches, leaving a switch passed as null and the providers as stored.
        /// </summary>
        /// <param name="enabled">True to enable web search, false to disable it, or null to leave it.</param>
        /// <param name="allowFallback">True to try the next provider when one fails, false not to, or null to leave it.</param>
        /// <returns>The change set (no ids; <see cref="ConfigChangeSet{TSaved}.Changed"/> tells whether the file changed).</returns>
        public ConfigChangeSet<List<ExternalSearchProviderConfig>> UpdateOptions(bool? enabled, bool? allowFallback)
        {
            return Run(ConfigChangeKindEnum.SetOptions, (document, list) =>
            {
                if (enabled.HasValue) document.ExternalSearch.Enabled = enabled.Value;
                if (allowFallback.HasValue) document.ExternalSearch.AllowFallback = allowFallback.Value;
            });
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// When the record just stored is the default, the others lose the flag.
        /// </summary>
        /// <param name="list">The records, changed in place.</param>
        /// <param name="index">The index of the record just stored.</param>
        protected override void OnRecordWritten(List<ExternalSearchProviderConfig> list, int index)
        {
            if (list == null || index < 0 || index >= list.Count || !list[index].IsDefault) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (i != index) list[i].IsDefault = false;
            }
        }

        #endregion
    }
}
