namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Helpers;
    using Mux.Core.Settings;

    /// <summary>
    /// Base of the stores for a list of records with ids in one configuration file (MCP servers, prompt profiles,
    /// subagents, hooks, custom commands, search providers). On top of the lock and parse-error guarantees of
    /// <see cref="ConfigDocumentStore{TDocument}"/>, it mints a PrettyId for a record without one, re-mints the later
    /// of two equal ids, and keeps a record's id across a whole-list save that lost it (matched by name). Change records
    /// through the type's mutations service (<see cref="ConfigRecordMutations{TDocument, TRecord}"/>); <see cref="Save"/>
    /// replaces the whole list.
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    /// <typeparam name="TDocument">The type the whole file deserializes to.</typeparam>
    /// <typeparam name="TRecord">The record type.</typeparam>
    public abstract class ConfigRecordStore<TDocument, TRecord> : ConfigDocumentStore<TDocument>
        where TDocument : class, new()
        where TRecord : class, IConfigRecord
    {
        #region Public-Members

        /// <summary>The PrettyId prefix of the record ids, from <see cref="Constants"/>.</summary>
        public abstract string IdPrefix { get; }

        /// <summary>The record type for messages, for example <c>MCP server</c>.</summary>
        public abstract string RecordKind { get; }

        /// <summary>True when two records may not share a name (compared case-insensitively). Default true.</summary>
        public virtual bool UniqueNames => true;

        #endregion

        #region Protected-Members

        /// <summary>The JSON property names from the document root to the records array, for example <c>servers</c>.</summary>
        protected abstract IReadOnlyList<string> RecordsPath { get; }

        /// <summary>
        /// True when <see cref="Load"/> returns an empty list for a file that does not parse or cannot be read, as the
        /// runtime readers of this type always have. Writes are refused either way. Default false (the load throws).
        /// </summary>
        protected virtual bool TolerateUnreadableFile => false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        protected ConfigRecordStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the records as stored. When a record has no id or shares one, ids are assigned and saved first, under
        /// the lock, so every reader sees the same ids; only the ids are added to the file. If that save cannot
        /// happen (the lock is busy or the directory is read-only), the records are returned as stored.
        /// </summary>
        /// <returns>The records; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON and the type does not tolerate that.</exception>
        public virtual List<TRecord> Load()
        {
            List<TRecord> records;
            try
            {
                records = RecordsOf(ReadDocument());
            }
            catch (Exception ex) when (TolerateUnreadableFile && (ex is JsonException || ex is IOException))
            {
                return new List<TRecord>();
            }

            return NeedsIds(records) ? TryEnsureIds(records) : records;
        }

        /// <summary>
        /// Load the records as stored (see <see cref="Load"/>).
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The records; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON and the type does not tolerate that.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public virtual async Task<List<TRecord>> LoadAsync(CancellationToken token)
        {
            List<TRecord> records;
            try
            {
                records = RecordsOf(await ReadDocumentAsync(token).ConfigureAwait(false));
            }
            catch (Exception ex) when (TolerateUnreadableFile && (ex is JsonException || ex is IOException))
            {
                return new List<TRecord>();
            }

            if (!NeedsIds(records)) return records;
            try
            {
                return await EnsureIdsAsync(token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is TimeoutException || ex is JsonException)
            {
                return records;
            }
        }

        /// <summary>
        /// Give every record a unique id and save the file if that changed it, under the lock. Only the ids are added
        /// to the file; nothing else in it is rewritten.
        /// </summary>
        /// <returns>The records as stored, with ids.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="ConfigDocumentStore{TDocument}.LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<TRecord> EnsureIds()
        {
            using (ConfigFileLock held = AcquireLock())
            {
                string json = File.Exists(FilePath) ? AtomicFile.ReadAllTextShared(FilePath) : string.Empty;
                TDocument document = ParseDocument(json);
                List<TRecord> records = RecordsOf(document);
                if (!AssignIds(records, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))) return records;
                WriteIdsLocked(json, document, records);
                return records;
            }
        }

        /// <summary>
        /// Give every record a unique id (see <see cref="EnsureIds"/>).
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The records as stored, with ids.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<TRecord>> EnsureIdsAsync(CancellationToken token)
        {
            using (ConfigFileLock held = await AcquireLockAsync(token).ConfigureAwait(false))
            {
                string json = File.Exists(FilePath) ? await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false) : string.Empty;
                TDocument document = ParseDocument(json);
                List<TRecord> records = RecordsOf(document);
                if (!AssignIds(records, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))) return records;
                WriteIdsLocked(json, document, records);
                return records;
            }
        }

        /// <summary>
        /// Replace the stored records with <paramref name="records"/>, normalized, under the lock. A record without an
        /// id takes the id its name has on disk now. The list passed in is not changed. Prefer the mutations service:
        /// a whole list built from an earlier read overwrites changes made since.
        /// </summary>
        /// <param name="records">The records to persist; null entries are skipped.</param>
        /// <returns>The records as saved, with their ids.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="records"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public virtual List<TRecord> Save(List<TRecord> records)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            List<TRecord> replacement = records.ToList();
            return Update(current =>
            {
                current.Clear();
                current.AddRange(replacement);
            });
        }

        /// <summary>
        /// Replace the stored records (see <see cref="Save"/>).
        /// </summary>
        /// <param name="records">The records to persist; null entries are skipped.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The records as saved, with their ids.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="records"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public virtual Task<List<TRecord>> SaveAsync(List<TRecord> records, CancellationToken token)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            List<TRecord> replacement = records.ToList();
            return UpdateAsync((document, current) =>
            {
                current.Clear();
                current.AddRange(replacement);
            }, token);
        }

        /// <summary>
        /// Apply a change to the records on disk under the lock: load the file (with ids assigned), let
        /// <paramref name="change"/> edit copies of the records in place, then normalize and save. Nothing is written
        /// when the change throws or leaves the file as it was.
        /// </summary>
        /// <param name="change">Edits the current records in place. Runs under the lock; never call back into a store of
        /// the same file from it.</param>
        /// <returns>The records as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<TRecord> Update(Action<List<TRecord>> change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return Update((document, records) => change(records));
        }

        /// <summary>
        /// Apply a change to the records on disk under the lock (see <see cref="Update(Action{List{TRecord}})"/>).
        /// </summary>
        /// <param name="change">Edits the current records in place. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The records as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<List<TRecord>> UpdateAsync(Action<List<TRecord>> change, CancellationToken token)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return UpdateAsync((document, records) => change(records), token);
        }

        /// <summary>
        /// Apply a change to the document and its records on disk under the lock (see <see cref="Update(Action{List{TRecord}})"/>).
        /// The change may also edit the rest of the document (for example the operational prompts beside the profiles).
        /// </summary>
        /// <param name="change">Edits the document and the current records in place. Runs under the lock.</param>
        /// <returns>The records as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<TRecord> Update(Action<TDocument, List<TRecord>> change)
        {
            return RecordsOf(ApplyRecords(change).Document);
        }

        /// <summary>
        /// Apply a change to the document and its records on disk under the lock (see <see cref="Update(Action{TDocument, List{TRecord}})"/>).
        /// </summary>
        /// <param name="change">Edits the document and the current records in place. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The records as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<TRecord>> UpdateAsync(Action<TDocument, List<TRecord>> change, CancellationToken token)
        {
            return RecordsOf((await ApplyRecordsAsync(change, token).ConfigureAwait(false)).Document);
        }

        /// <summary>
        /// Normalize a list for persistence: copies with unique ids (a record without one takes the id its name has in
        /// <paramref name="current"/> when that name is unique there and the id is free, else a new one; the later of
        /// two equal ids is re-minted), then the type's own rules (for example exactly one active prompt profile).
        /// </summary>
        /// <param name="records">The records; null entries are skipped. Not changed.</param>
        /// <param name="current">The records on disk now, used to keep ids across saves that lost them; may be empty.</param>
        /// <returns>The normalized copies.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public List<TRecord> Normalize(List<TRecord> records, List<TRecord> current)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            if (current == null) throw new ArgumentNullException(nameof(current));
            Dictionary<string, string> idsByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, TRecord> group in current.Where(r => r != null && !string.IsNullOrWhiteSpace(r.Name)).GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (group.Count() == 1 && !string.IsNullOrEmpty(group.First().Id)) idsByName[group.Key] = group.First().Id!;
            }

            List<TRecord> copies = records.Where(r => r != null).Select(CloneRecord).ToList();
            AssignIds(copies, idsByName);
            NormalizeRecords(copies);
            return copies;
        }

        #endregion

        #region Internal-Methods

        /// <summary>Apply a change under the lock and return the document as saved with its hashes.</summary>
        /// <param name="change">The change.</param>
        /// <returns>The result.</returns>
        internal ConfigWriteResult<TDocument> ApplyRecords(Action<TDocument, List<TRecord>> change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return Apply(document => ChangeRecords(document, change));
        }

        /// <summary>Apply a change under the lock and return the document as saved with its hashes.</summary>
        /// <param name="change">The change.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The result.</returns>
        internal Task<ConfigWriteResult<TDocument>> ApplyRecordsAsync(Action<TDocument, List<TRecord>> change, CancellationToken token)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return ApplyAsync(document => ChangeRecords(document, change), token);
        }

        /// <summary>The records of a document, without null entries; never null.</summary>
        /// <param name="document">The document.</param>
        /// <returns>The records (the document's own list).</returns>
        internal List<TRecord> RecordsOf(TDocument document)
        {
            List<TRecord> records = GetRecords(document) ?? new List<TRecord>();
            records.RemoveAll(r => r == null);
            return records;
        }

        #endregion

        #region Protected-Methods

        /// <summary>The records list of a document, or null when it has none.</summary>
        /// <param name="document">The document.</param>
        /// <returns>The document's own list.</returns>
        protected abstract List<TRecord>? GetRecords(TDocument document);

        /// <summary>Set the records list of a document.</summary>
        /// <param name="document">The document.</param>
        /// <param name="records">The records.</param>
        protected abstract void SetRecords(TDocument document, List<TRecord> records);

        /// <summary>
        /// Apply the type's own rules to a list about to be saved, in place (for example exactly one active profile).
        /// Must be idempotent. Default: nothing.
        /// </summary>
        /// <param name="records">The records.</param>
        protected virtual void NormalizeRecords(List<TRecord> records)
        {
        }

        /// <summary>
        /// A deep copy of a record. Default: a JSON round trip, which copies every persisted field.
        /// </summary>
        /// <param name="record">The record.</param>
        /// <returns>The copy.</returns>
        protected internal virtual TRecord CloneRecord(TRecord record)
        {
            return ConfigJson.Deserialize<TRecord>(ConfigJson.Serialize(record))!;
        }

        /// <inheritdoc/>
        protected override TDocument NormalizeDocument(TDocument document)
        {
            List<TRecord> records = RecordsOf(document);
            AssignIds(records, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            NormalizeRecords(records);
            SetRecords(document, records);
            return document;
        }

        #endregion

        #region Private-Methods

        private void ChangeRecords(TDocument document, Action<TDocument, List<TRecord>> change)
        {
            List<TRecord> current = RecordsOf(document);
            List<TRecord> working = current.Select(CloneRecord).ToList();
            change(document, working);
            SetRecords(document, Normalize(working, current));
        }

        private List<TRecord> TryEnsureIds(List<TRecord> records)
        {
            try
            {
                return EnsureIds();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is TimeoutException || ex is JsonException)
            {
                return records;
            }
        }

        // Adds the ids to the file's own JSON, leaving every other value as the user wrote it. Record objects map to the
        // parsed list in order (RecordsOf drops only null entries). Falls back to a full write when the shapes differ.
        private void WriteIdsLocked(string json, TDocument document, List<TRecord> records)
        {
            JsonNode? root = string.IsNullOrWhiteSpace(json) ? null : JsonNode.Parse(json, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            JsonArray? array = Navigate(root) as JsonArray;
            List<JsonObject> items = array == null ? new List<JsonObject>() : array.OfType<JsonObject>().ToList();
            if (root == null || array == null || items.Count != records.Count || array.Count(n => n != null) != items.Count)
            {
                SetRecords(document, records);
                AtomicFile.WriteAllText(FilePath, ConfigJson.Serialize(NormalizeDocument(document)));
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                foreach (string key in items[i].Select(p => p.Key).Where(k => string.Equals(k, "id", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    items[i].Remove(key);
                }

                items[i]["id"] = records[i].Id;
            }

            AtomicFile.WriteAllText(FilePath, root.ToJsonString(ConfigJson.WriteOptions));
        }

        private JsonNode? Navigate(JsonNode? root)
        {
            JsonNode? node = root;
            foreach (string name in RecordsPath)
            {
                if (!(node is JsonObject obj)) return null;
                JsonNode? next = null;
                foreach (KeyValuePair<string, JsonNode?> property in obj)
                {
                    if (string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)) next = property.Value;
                }

                node = next;
            }

            return node;
        }

        private static bool NeedsIds(List<TRecord> records)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (TRecord record in records)
            {
                if (string.IsNullOrEmpty(record.Id) || !seen.Add(record.Id!)) return true;
            }

            return false;
        }

        // Gives every record a unique id in place: a missing id comes from knownIds by name when free, else is minted,
        // and the later of two equal ids is re-minted. Returns true when anything changed.
        private bool AssignIds(List<TRecord> records, Dictionary<string, string> knownIds)
        {
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            foreach (TRecord record in records)
            {
                if (!string.IsNullOrEmpty(record.Id)) used.Add(record.Id!);
            }

            bool changed = false;
            HashSet<string> claimed = new HashSet<string>(StringComparer.Ordinal);
            foreach (TRecord record in records)
            {
                if (!string.IsNullOrEmpty(record.Id) && claimed.Add(record.Id!)) continue;

                string? id = null;
                if (string.IsNullOrEmpty(record.Id) && !string.IsNullOrWhiteSpace(record.Name)
                    && knownIds.TryGetValue(record.Name, out string? known) && !used.Contains(known))
                {
                    id = known;
                }

                record.Id = id ?? IdGenerator.NewId(IdPrefix);
                used.Add(record.Id!);
                claimed.Add(record.Id!);
                changed = true;
            }

            return changed;
        }

        #endregion
    }
}
