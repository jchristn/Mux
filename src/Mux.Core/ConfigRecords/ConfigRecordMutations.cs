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
    /// The way to change the records of one configuration file. Each operation takes the file's lock, applies one
    /// change to the file as it is now (never to a list read earlier), saves, and returns a
    /// <see cref="ConfigChangeSet{TSaved}"/> naming exactly the records that changed. Records are addressed by id.
    /// Operations on one record accept an optional <c>ifMatch</c> revision (see <see cref="Revision"/>); when given and
    /// stale, nothing is written.
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    /// <typeparam name="TDocument">The type the whole file deserializes to.</typeparam>
    /// <typeparam name="TRecord">The record type.</typeparam>
    public class ConfigRecordMutations<TDocument, TRecord>
        where TDocument : class, new()
        where TRecord : class, IConfigRecord
    {
        #region Public-Members

        /// <summary>The store the changes are saved through.</summary>
        public ConfigRecordStore<TDocument, TRecord> Store { get; }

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
        public ConfigRecordMutations(ConfigRecordStore<TDocument, TRecord> store, EndpointChangeOriginEnum origin)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            Origin = origin;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The revision of a record: a hash of every stored field, for <c>ifMatch</c> checks and ETags.
        /// </summary>
        /// <param name="record">The record.</param>
        /// <returns>A lowercase hex SHA-256.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        public static string Revision(TRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return ConfigDocumentStore<TDocument>.Hash(ConfigJson.Serialize(record));
        }

        /// <summary>
        /// The record with an id, as stored now.
        /// </summary>
        /// <param name="id">The id.</param>
        /// <returns>The record, or null when no record has the id.</returns>
        public TRecord? Find(string id)
        {
            return Store.Load().FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.Ordinal));
        }

        /// <summary>
        /// Add a record. A supplied id is kept when free; otherwise one is minted.
        /// </summary>
        /// <param name="record">The record; copied, not changed.</param>
        /// <returns>The change set; its id is the new record's.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank and the type's names are unique.</exception>
        /// <exception cref="ConfigRecordConflictException">The name or id is taken.</exception>
        public ConfigChangeSet<List<TRecord>> Add(TRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return Run(ConfigChangeKindEnum.Add, (document, list) => AddTo(list, record));
        }

        /// <summary>Add a record (see <see cref="Add"/>).</summary>
        /// <param name="record">The record; copied, not changed.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank and the type's names are unique.</exception>
        /// <exception cref="ConfigRecordConflictException">The name or id is taken.</exception>
        public Task<ConfigChangeSet<List<TRecord>>> AddAsync(TRecord record, CancellationToken token)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return RunAsync(ConfigChangeKindEnum.Add, (document, list) => AddTo(list, record), token);
        }

        /// <summary>
        /// Replace one record with <paramref name="record"/>, keeping its id and position.
        /// </summary>
        /// <param name="id">The record id.</param>
        /// <param name="record">The new value; copied, not changed. Its own id is ignored.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null to skip the check.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank and the type's names are unique.</exception>
        /// <exception cref="ConfigRecordNotFoundException">No record has <paramref name="id"/>.</exception>
        /// <exception cref="ConfigRecordConflictException">Another record has the name.</exception>
        /// <exception cref="ConfigRecordPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public ConfigChangeSet<List<TRecord>> Replace(string id, TRecord record, string? ifMatch = null)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return Run(ConfigChangeKindEnum.Replace, (document, list) => ReplaceIn(list, id, record, ifMatch));
        }

        /// <summary>Replace one record (see <see cref="Replace"/>).</summary>
        /// <param name="id">The record id.</param>
        /// <param name="record">The new value; copied, not changed.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        /// <exception cref="ConfigRecordNotFoundException">No record has <paramref name="id"/>.</exception>
        /// <exception cref="ConfigRecordConflictException">Another record has the name.</exception>
        /// <exception cref="ConfigRecordPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public Task<ConfigChangeSet<List<TRecord>>> ReplaceAsync(string id, TRecord record, string? ifMatch, CancellationToken token)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return RunAsync(ConfigChangeKindEnum.Replace, (document, list) => ReplaceIn(list, id, record, ifMatch), token);
        }

        /// <summary>
        /// Delete one record.
        /// </summary>
        /// <param name="id">The record id.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ConfigRecordNotFoundException">No record has <paramref name="id"/>.</exception>
        /// <exception cref="ConfigRecordPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public ConfigChangeSet<List<TRecord>> Delete(string id, string? ifMatch = null)
        {
            return Run(ConfigChangeKindEnum.Delete, (document, list) => list.RemoveAt(IndexOf(list, id, ifMatch)));
        }

        /// <summary>Delete one record (see <see cref="Delete"/>).</summary>
        /// <param name="id">The record id.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ConfigRecordNotFoundException">No record has <paramref name="id"/>.</exception>
        /// <exception cref="ConfigRecordPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public Task<ConfigChangeSet<List<TRecord>>> DeleteAsync(string id, string? ifMatch, CancellationToken token)
        {
            return RunAsync(ConfigChangeKindEnum.Delete, (document, list) => list.RemoveAt(IndexOf(list, id, ifMatch)), token);
        }

        /// <summary>
        /// Replace the whole list with one built from the records on disk now, under the lock, so a builder that
        /// merges (for example keeping a stored secret the caller left blank) sees the current values. A record the
        /// builder returns without an id keeps the id its name has on disk. Names are not checked here: the
        /// whole-collection routes that use this (until P3.1 removes them) keep their own validation.
        /// </summary>
        /// <param name="build">Given copies of the current records, returns the new list. Runs under the lock.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="build"/> is null.</exception>
        public ConfigChangeSet<List<TRecord>> ReplaceAll(Func<List<TRecord>, List<TRecord>> build)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            return Run(ConfigChangeKindEnum.ReplaceAll, (document, list) => ReplaceAllIn(list, build));
        }

        /// <summary>Replace the whole list (see <see cref="ReplaceAll"/>).</summary>
        /// <param name="build">Given copies of the current records, returns the new list. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="build"/> is null.</exception>
        public Task<ConfigChangeSet<List<TRecord>>> ReplaceAllAsync(Func<List<TRecord>, List<TRecord>> build, CancellationToken token)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            return RunAsync(ConfigChangeKindEnum.ReplaceAll, (document, list) => ReplaceAllIn(list, build), token);
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// Apply one change under the lock and describe it.
        /// </summary>
        /// <param name="kind">The operation, for the change set.</param>
        /// <param name="change">Edits the document and copies of the current records in place. Runs under the lock.</param>
        /// <returns>The change set.</returns>
        protected ConfigChangeSet<List<TRecord>> Run(ConfigChangeKindEnum kind, Action<TDocument, List<TRecord>> change)
        {
            List<TRecord> before = new List<TRecord>();
            ConfigWriteResult<TDocument> result = Store.ApplyRecords((document, list) =>
            {
                before.AddRange(list.Select(Store.CloneRecord));
                change(document, list);
            });
            return BuildChangeSet(kind, before, result);
        }

        /// <summary>
        /// Apply one change under the lock and describe it.
        /// </summary>
        /// <param name="kind">The operation, for the change set.</param>
        /// <param name="change">Edits the document and copies of the current records in place. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        protected async Task<ConfigChangeSet<List<TRecord>>> RunAsync(ConfigChangeKindEnum kind, Action<TDocument, List<TRecord>> change, CancellationToken token)
        {
            List<TRecord> before = new List<TRecord>();
            ConfigWriteResult<TDocument> result = await Store.ApplyRecordsAsync((document, list) =>
            {
                before.AddRange(list.Select(Store.CloneRecord));
                change(document, list);
            }, token).ConfigureAwait(false);
            return BuildChangeSet(kind, before, result);
        }

        /// <summary>
        /// The index of the record with an id, checking the caller's revision when given.
        /// </summary>
        /// <param name="list">The records.</param>
        /// <param name="id">The id.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <returns>The index.</returns>
        /// <exception cref="ConfigRecordNotFoundException">No record has <paramref name="id"/>.</exception>
        /// <exception cref="ConfigRecordPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        protected int IndexOf(List<TRecord> list, string id, string? ifMatch)
        {
            if (list == null) throw new ArgumentNullException(nameof(list));
            if (string.IsNullOrWhiteSpace(id)) throw new ConfigRecordNotFoundException(Store.RecordKind, id ?? string.Empty);
            int index = list.FindIndex(r => string.Equals(r.Id, id, StringComparison.Ordinal));
            if (index < 0) throw new ConfigRecordNotFoundException(Store.RecordKind, id);
            if (ifMatch != null)
            {
                string revision = Revision(list[index]);
                if (!string.Equals(revision, ifMatch.Trim().Trim('"'), StringComparison.Ordinal))
                {
                    throw new ConfigRecordPreconditionFailedException(id, ifMatch, revision);
                }
            }

            return index;
        }

        #endregion

        #region Private-Methods

        private ConfigChangeSet<List<TRecord>> BuildChangeSet(ConfigChangeKindEnum kind, List<TRecord> before, ConfigWriteResult<TDocument> result)
        {
            List<TRecord> after = Store.RecordsOf(result.Document);
            Dictionary<string, string> beforeById = Revisions(before);
            Dictionary<string, string> afterById = Revisions(after);
            ConfigChangeSet<List<TRecord>> changes = new ConfigChangeSet<List<TRecord>>
            {
                Kind = kind,
                Origin = Origin,
                RecordKind = Store.RecordKind,
                BeforeHash = result.BeforeHash,
                AfterHash = result.AfterHash,
                TimestampUtc = DateTime.UtcNow,
                Saved = after
            };

            IEnumerable<string> ids = afterById.Keys.Concat(beforeById.Keys.Where(id => !afterById.ContainsKey(id)));
            foreach (string id in ids)
            {
                beforeById.TryGetValue(id, out string? previous);
                afterById.TryGetValue(id, out string? current);
                if (!string.Equals(previous, current, StringComparison.Ordinal)) changes.Ids.Add(id);
            }

            return changes;
        }

        private static Dictionary<string, string> Revisions(List<TRecord> records)
        {
            Dictionary<string, string> revisions = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (TRecord record in records)
            {
                if (!string.IsNullOrEmpty(record.Id) && !revisions.ContainsKey(record.Id!)) revisions[record.Id!] = Revision(record);
            }

            return revisions;
        }

        private void AddTo(List<TRecord> list, TRecord record)
        {
            TRecord copy = Store.CloneRecord(record);
            CheckName(list, copy.Name, null);
            if (!string.IsNullOrEmpty(copy.Id) && list.Any(r => string.Equals(r.Id, copy.Id, StringComparison.Ordinal)))
            {
                throw new ConfigRecordConflictException(copy.Id!, "A " + Store.RecordKind + " with id '" + copy.Id + "' already exists.");
            }

            list.Add(copy);
        }

        private void ReplaceIn(List<TRecord> list, string id, TRecord record, string? ifMatch)
        {
            int index = IndexOf(list, id, ifMatch);
            TRecord copy = Store.CloneRecord(record);
            copy.Id = id;
            CheckName(list, copy.Name, id);
            list[index] = copy;
        }

        private void ReplaceAllIn(List<TRecord> list, Func<List<TRecord>, List<TRecord>> build)
        {
            List<TRecord> built = build(list.Select(Store.CloneRecord).ToList()) ?? new List<TRecord>();
            List<TRecord> replacement = built.Where(r => r != null).ToList();
            list.Clear();
            list.AddRange(replacement);
        }

        private void CheckName(List<TRecord> list, string? name, string? exceptId)
        {
            if (!Store.UniqueNames) return;
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A " + Store.RecordKind + " name is required.", nameof(name));
            bool taken = list.Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)
                && (exceptId == null || !string.Equals(r.Id, exceptId, StringComparison.Ordinal)));
            if (taken) throw new ConfigRecordConflictException(name!, "A " + Store.RecordKind + " named '" + name + "' already exists.");
        }

        #endregion
    }
}
