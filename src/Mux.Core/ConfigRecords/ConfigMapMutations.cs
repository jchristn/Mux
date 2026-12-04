namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Settings;

    /// <summary>
    /// The way to change the keyed entries of one configuration file (keybindings, pricing). Each operation takes the
    /// file's lock, applies one change to the file as it is now, saves, and returns a
    /// <see cref="ConfigChangeSet{TSaved}"/> naming exactly the keys that changed.
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    /// <typeparam name="TDocument">The type the whole file deserializes to.</typeparam>
    /// <typeparam name="TValue">The entry value type.</typeparam>
    public class ConfigMapMutations<TDocument, TValue>
        where TDocument : class, new()
    {
        #region Public-Members

        /// <summary>The store the changes are saved through.</summary>
        public ConfigMapStore<TDocument, TValue> Store { get; }

        /// <summary>The origin recorded on every change set from this instance.</summary>
        public EndpointChangeOriginEnum Origin { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public ConfigMapMutations(ConfigMapStore<TDocument, TValue> store, EndpointChangeOriginEnum origin)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            Origin = origin;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Add or replace one entry.
        /// </summary>
        /// <param name="key">The key; trimmed.</param>
        /// <param name="value">The value.</param>
        /// <returns>The change set (empty when the entry already had the value).</returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> is blank.</exception>
        public ConfigChangeSet<Dictionary<string, TValue>> Set(string key, TValue value)
        {
            string trimmed = RequireKey(key);
            return Run(ConfigChangeKindEnum.Set, (document, map) => map[trimmed] = value);
        }

        /// <summary>Add or replace one entry (see <see cref="Set"/>).</summary>
        /// <param name="key">The key; trimmed.</param>
        /// <param name="value">The value.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> is blank.</exception>
        public Task<ConfigChangeSet<Dictionary<string, TValue>>> SetAsync(string key, TValue value, CancellationToken token)
        {
            string trimmed = RequireKey(key);
            return RunAsync(ConfigChangeKindEnum.Set, (document, map) => map[trimmed] = value, token);
        }

        /// <summary>
        /// Remove one entry.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ConfigRecordNotFoundException">No entry has <paramref name="key"/>.</exception>
        public ConfigChangeSet<Dictionary<string, TValue>> Remove(string key)
        {
            return Run(ConfigChangeKindEnum.Remove, (document, map) => RemoveFrom(map, key));
        }

        /// <summary>Remove one entry (see <see cref="Remove"/>).</summary>
        /// <param name="key">The key.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ConfigRecordNotFoundException">No entry has <paramref name="key"/>.</exception>
        public Task<ConfigChangeSet<Dictionary<string, TValue>>> RemoveAsync(string key, CancellationToken token)
        {
            return RunAsync(ConfigChangeKindEnum.Remove, (document, map) => RemoveFrom(map, key), token);
        }

        /// <summary>
        /// Replace every entry. Used by the whole-collection routes until P3.1 removes them.
        /// </summary>
        /// <param name="entries">The new entries; blank keys are dropped. Not changed.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
        public ConfigChangeSet<Dictionary<string, TValue>> ReplaceAll(IDictionary<string, TValue> entries)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            List<KeyValuePair<string, TValue>> copy = entries.ToList();
            return Run(ConfigChangeKindEnum.ReplaceAll, (document, map) => ReplaceIn(map, copy));
        }

        /// <summary>Replace every entry (see <see cref="ReplaceAll"/>).</summary>
        /// <param name="entries">The new entries; blank keys are dropped. Not changed.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
        public Task<ConfigChangeSet<Dictionary<string, TValue>>> ReplaceAllAsync(IDictionary<string, TValue> entries, CancellationToken token)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            List<KeyValuePair<string, TValue>> copy = entries.ToList();
            return RunAsync(ConfigChangeKindEnum.ReplaceAll, (document, map) => ReplaceIn(map, copy), token);
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// Apply one change under the lock and describe it.
        /// </summary>
        /// <param name="kind">The operation, for the change set.</param>
        /// <param name="change">Edits the document and a copy of its entries in place. Runs under the lock.</param>
        /// <returns>The change set.</returns>
        protected ConfigChangeSet<Dictionary<string, TValue>> Run(ConfigChangeKindEnum kind, Action<TDocument, Dictionary<string, TValue>> change)
        {
            Dictionary<string, string> before = new Dictionary<string, string>(StringComparer.Ordinal);
            ConfigWriteResult<TDocument> result = Store.ApplyEntries((document, map) =>
            {
                Capture(map, before);
                change(document, map);
            });
            return BuildChangeSet(kind, before, result);
        }

        /// <summary>
        /// Apply one change under the lock and describe it.
        /// </summary>
        /// <param name="kind">The operation, for the change set.</param>
        /// <param name="change">Edits the document and a copy of its entries in place. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        protected async Task<ConfigChangeSet<Dictionary<string, TValue>>> RunAsync(ConfigChangeKindEnum kind, Action<TDocument, Dictionary<string, TValue>> change, CancellationToken token)
        {
            Dictionary<string, string> before = new Dictionary<string, string>(StringComparer.Ordinal);
            ConfigWriteResult<TDocument> result = await Store.ApplyEntriesAsync((document, map) =>
            {
                Capture(map, before);
                change(document, map);
            }, token).ConfigureAwait(false);
            return BuildChangeSet(kind, before, result);
        }

        #endregion

        #region Private-Methods

        private ConfigChangeSet<Dictionary<string, TValue>> BuildChangeSet(ConfigChangeKindEnum kind, Dictionary<string, string> before, ConfigWriteResult<TDocument> result)
        {
            Dictionary<string, TValue> after = Store.EntriesOf(result.Document);
            Dictionary<string, string> afterJson = new Dictionary<string, string>(StringComparer.Ordinal);
            Capture(after, afterJson);
            ConfigChangeSet<Dictionary<string, TValue>> changes = new ConfigChangeSet<Dictionary<string, TValue>>
            {
                Kind = kind,
                Origin = Origin,
                RecordKind = Store.EntryKind,
                BeforeHash = result.BeforeHash,
                AfterHash = result.AfterHash,
                TimestampUtc = DateTime.UtcNow,
                Saved = after
            };

            foreach (string key in afterJson.Keys.Concat(before.Keys.Where(k => !afterJson.ContainsKey(k))))
            {
                before.TryGetValue(key, out string? previous);
                afterJson.TryGetValue(key, out string? current);
                if (!string.Equals(previous, current, StringComparison.Ordinal)) changes.Ids.Add(key);
            }

            return changes;
        }

        private static void Capture(Dictionary<string, TValue> map, Dictionary<string, string> into)
        {
            foreach (KeyValuePair<string, TValue> entry in map)
            {
                into[entry.Key] = ConfigJson.Serialize(entry.Value);
            }
        }

        private void RemoveFrom(Dictionary<string, TValue> map, string key)
        {
            string trimmed = (key ?? string.Empty).Trim();
            if (trimmed.Length == 0 || !map.Remove(trimmed)) throw new ConfigRecordNotFoundException(Store.EntryKind, key ?? string.Empty);
        }

        private static void ReplaceIn(Dictionary<string, TValue> map, List<KeyValuePair<string, TValue>> entries)
        {
            map.Clear();
            foreach (KeyValuePair<string, TValue> entry in entries)
            {
                if (!string.IsNullOrWhiteSpace(entry.Key)) map[entry.Key.Trim()] = entry.Value;
            }
        }

        private static string RequireKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A key is required.", nameof(key));
            return key.Trim();
        }

        #endregion
    }
}
