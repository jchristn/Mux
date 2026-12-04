namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Turns the actions of a configuration editor (a desktop window, a terminal modal) into single
    /// <see cref="ConfigRecordMutations{TDocument, TRecord}"/> calls, so each action changes only the record it names in
    /// the file as it is now. An editor that read the list earlier never writes that stale list back over records
    /// another surface added, changed, or deleted in the meantime. Every method returns the records as saved, for the
    /// caller to redisplay.
    /// <para>Thread safety: safe to use concurrently; every call is one locked load-modify-save.</para>
    /// </summary>
    /// <typeparam name="TDocument">The type the whole file deserializes to.</typeparam>
    /// <typeparam name="TRecord">The record type.</typeparam>
    public sealed class ConfigRecordEditor<TDocument, TRecord>
        where TDocument : class, new()
        where TRecord : class, IConfigRecord
    {
        #region Public-Members

        /// <summary>The mutations service the editor writes through.</summary>
        public ConfigRecordMutations<TDocument, TRecord> Mutations { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a mutations service.
        /// </summary>
        /// <param name="mutations">The mutations service, for example <c>new PromptProfileMutations(dir, EndpointChangeOriginEnum.Local)</c>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="mutations"/> is null.</exception>
        public ConfigRecordEditor(ConfigRecordMutations<TDocument, TRecord> mutations)
        {
            Mutations = mutations ?? throw new ArgumentNullException(nameof(mutations));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The records as stored now.
        /// </summary>
        /// <returns>The records.</returns>
        /// <exception cref="Mux.Core.Settings.ConfigFileJsonException">The file does not parse.</exception>
        public List<TRecord> Load()
        {
            return Mutations.Store.Load();
        }

        /// <summary>
        /// A copy of a record to compare against after a form edited the original in place.
        /// </summary>
        /// <param name="record">The record.</param>
        /// <returns>The copy.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        public TRecord Snapshot(TRecord record)
        {
            return ConfigRecordFields.Copy(record);
        }

        /// <summary>
        /// Add a new record.
        /// </summary>
        /// <param name="record">The record as the form saved it; copied, not changed.</param>
        /// <returns>The records as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank and the type's names are unique.</exception>
        /// <exception cref="ConfigRecordConflictException">The name is in use.</exception>
        public List<TRecord> Add(TRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return Saved(Mutations.Add(record));
        }

        /// <summary>
        /// Save an edit made in a form: only the fields that differ between <paramref name="before"/> and
        /// <paramref name="after"/> are written, so a field changed elsewhere since the form opened keeps its value.
        /// </summary>
        /// <param name="before">A copy taken when the form opened (see <see cref="Snapshot"/>); its id names the record.</param>
        /// <param name="after">The record as the form saved it.</param>
        /// <returns>The records as saved (unchanged when the form changed nothing).</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ConfigRecordNotFoundException">The record was deleted elsewhere, or has no id.</exception>
        /// <exception cref="ConfigRecordConflictException">The edit renames it to a name in use.</exception>
        public List<TRecord> Edit(TRecord before, TRecord after)
        {
            if (before == null) throw new ArgumentNullException(nameof(before));
            if (after == null) throw new ArgumentNullException(nameof(after));
            if (ConfigRecordFields.Differences(before, after).Count == 0) return Load();
            return Saved(Mutations.Patch(before.Id ?? string.Empty, before, after));
        }

        /// <summary>
        /// Delete one record. Deleting one that is already gone is not an error.
        /// </summary>
        /// <param name="id">The record id.</param>
        /// <returns>The records as saved.</returns>
        public List<TRecord> Delete(string? id)
        {
            try
            {
                return Saved(Mutations.Delete(id ?? string.Empty));
            }
            catch (ConfigRecordNotFoundException)
            {
                return Load();
            }
        }

        /// <summary>
        /// Save the edits made to a copy of the whole list in one change (see
        /// <see cref="ConfigRecordMutations{TDocument, TRecord}.ApplyEdits"/>).
        /// </summary>
        /// <param name="before">The records as the editor read them.</param>
        /// <param name="after">The records as the editor left them.</param>
        /// <returns>The records as saved.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ConfigRecordConflictException">A name is taken.</exception>
        public List<TRecord> ApplyEdits(IEnumerable<TRecord> before, IEnumerable<TRecord> after)
        {
            return Saved(Mutations.ApplyEdits(before, after));
        }

        #endregion

        #region Private-Methods

        private static List<TRecord> Saved(ConfigChangeSet<List<TRecord>> changes)
        {
            return changes.Saved ?? new List<TRecord>();
        }

        #endregion
    }
}
