namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Settings;

    /// <summary>
    /// Base of the stores for a map of keyed entries in one configuration file (keybindings keyed by command id,
    /// pricing keyed by model). The key is the entry's id, so no id is minted. On top of the lock and parse-error
    /// guarantees of <see cref="ConfigDocumentStore{TDocument}"/>, entries with a blank key are dropped. Change entries
    /// through the type's mutations service (<see cref="ConfigMapMutations{TDocument, TValue}"/>).
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    /// <typeparam name="TDocument">The type the whole file deserializes to.</typeparam>
    /// <typeparam name="TValue">The entry value type.</typeparam>
    public abstract class ConfigMapStore<TDocument, TValue> : ConfigDocumentStore<TDocument>
        where TDocument : class, new()
    {
        #region Public-Members

        /// <summary>The entry type for messages, for example <c>keybinding</c>.</summary>
        public abstract string EntryKind { get; }

        /// <summary>How keys compare. Default ordinal.</summary>
        public virtual StringComparer KeyComparer => StringComparer.Ordinal;

        #endregion

        #region Protected-Members

        /// <summary>
        /// True when <see cref="LoadEntries"/> returns the entries of <see cref="ConfigDocumentStore{TDocument}.CreateDocument"/>
        /// for a file that does not parse or cannot be read. Writes are refused either way. Default false.
        /// </summary>
        protected virtual bool TolerateUnreadableFile => false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        protected ConfigMapStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the entries.
        /// </summary>
        /// <returns>The entries (blank keys dropped); those of a new document when the file is missing.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON and the type does not tolerate that.</exception>
        public Dictionary<string, TValue> LoadEntries()
        {
            try
            {
                return EntriesOf(ReadDocument());
            }
            catch (Exception ex) when (TolerateUnreadableFile && (ex is JsonException || ex is IOException))
            {
                return EntriesOf(CreateDocument());
            }
        }

        /// <summary>
        /// Load the entries (see <see cref="LoadEntries"/>).
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The entries.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON and the type does not tolerate that.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<Dictionary<string, TValue>> LoadEntriesAsync(CancellationToken token)
        {
            try
            {
                return EntriesOf(await ReadDocumentAsync(token).ConfigureAwait(false));
            }
            catch (Exception ex) when (TolerateUnreadableFile && (ex is JsonException || ex is IOException))
            {
                return EntriesOf(CreateDocument());
            }
        }

        /// <summary>
        /// Apply a change to the document and its entries on disk under the lock. Nothing is written when the change
        /// throws or leaves the file as it was.
        /// </summary>
        /// <param name="change">Edits the document and a copy of its entries in place. Runs under the lock; never call
        /// back into a store of the same file from it.</param>
        /// <returns>The entries as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public Dictionary<string, TValue> Update(Action<TDocument, Dictionary<string, TValue>> change)
        {
            return EntriesOf(ApplyEntries(change).Document);
        }

        /// <summary>
        /// Apply a change to the document and its entries on disk under the lock (see <see cref="Update"/>).
        /// </summary>
        /// <param name="change">Edits the document and a copy of its entries in place. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The entries as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<Dictionary<string, TValue>> UpdateAsync(Action<TDocument, Dictionary<string, TValue>> change, CancellationToken token)
        {
            return EntriesOf((await ApplyEntriesAsync(change, token).ConfigureAwait(false)).Document);
        }

        #endregion

        #region Internal-Methods

        /// <summary>Apply a change under the lock and return the document as saved with its hashes.</summary>
        /// <param name="change">The change.</param>
        /// <returns>The result.</returns>
        internal ConfigWriteResult<TDocument> ApplyEntries(Action<TDocument, Dictionary<string, TValue>> change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return Apply(document => ChangeEntries(document, change));
        }

        /// <summary>Apply a change under the lock and return the document as saved with its hashes.</summary>
        /// <param name="change">The change.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The result.</returns>
        internal Task<ConfigWriteResult<TDocument>> ApplyEntriesAsync(Action<TDocument, Dictionary<string, TValue>> change, CancellationToken token)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return ApplyAsync(document => ChangeEntries(document, change), token);
        }

        /// <summary>A copy of the entries of a document, blank keys dropped; never null.</summary>
        /// <param name="document">The document.</param>
        /// <returns>The entries.</returns>
        internal Dictionary<string, TValue> EntriesOf(TDocument document)
        {
            Dictionary<string, TValue> result = new Dictionary<string, TValue>(KeyComparer);
            Dictionary<string, TValue>? stored = GetEntries(document);
            if (stored == null) return result;
            foreach (KeyValuePair<string, TValue> entry in stored)
            {
                if (!string.IsNullOrWhiteSpace(entry.Key)) result[entry.Key] = entry.Value;
            }

            return result;
        }

        #endregion

        #region Protected-Methods

        /// <summary>The entries of a document, or null when it has none.</summary>
        /// <param name="document">The document.</param>
        /// <returns>The document's own map.</returns>
        protected abstract Dictionary<string, TValue>? GetEntries(TDocument document);

        /// <summary>Set the entries of a document.</summary>
        /// <param name="document">The document.</param>
        /// <param name="entries">The entries.</param>
        protected abstract void SetEntries(TDocument document, Dictionary<string, TValue> entries);

        /// <summary>
        /// A deep copy of an entry value. Default: a JSON round trip.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The copy.</returns>
        protected virtual TValue CloneValue(TValue value)
        {
            return ConfigJson.Deserialize<TValue>(ConfigJson.Serialize(value))!;
        }

        /// <inheritdoc/>
        protected override TDocument NormalizeDocument(TDocument document)
        {
            SetEntries(document, EntriesOf(document));
            return document;
        }

        #endregion

        #region Private-Methods

        private void ChangeEntries(TDocument document, Action<TDocument, Dictionary<string, TValue>> change)
        {
            Dictionary<string, TValue> working = new Dictionary<string, TValue>(KeyComparer);
            foreach (KeyValuePair<string, TValue> entry in EntriesOf(document))
            {
                working[entry.Key] = CloneValue(entry.Value);
            }

            change(document, working);
            Dictionary<string, TValue> cleaned = new Dictionary<string, TValue>(KeyComparer);
            foreach (KeyValuePair<string, TValue> entry in working.Where(e => !string.IsNullOrWhiteSpace(e.Key)))
            {
                cleaned[entry.Key.Trim()] = entry.Value;
            }

            SetEntries(document, cleaned);
        }

        #endregion
    }
}
