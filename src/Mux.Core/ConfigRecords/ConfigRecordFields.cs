namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using Mux.Core.Settings;

    /// <summary>
    /// Field-level comparison and merge of configuration records, by their stored (top-level JSON) fields. A form that
    /// edits a copy of a record uses <see cref="Differences{TRecord}"/> to find the fields the user changed and
    /// <see cref="Merge{TRecord}"/> to write only those onto the record as it is now, so a field changed elsewhere since
    /// the form opened keeps its new value. The id is never a difference.
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class ConfigRecordFields
    {
        #region Public-Methods

        /// <summary>
        /// The stored fields whose value differs between two versions of a record, excluding the id. A missing version
        /// counts as a record with no fields.
        /// </summary>
        /// <typeparam name="TRecord">The record type.</typeparam>
        /// <param name="before">The earlier version, or null.</param>
        /// <param name="after">The later version, or null.</param>
        /// <returns>The differing field names as stored, sorted ordinally; empty when nothing changed.</returns>
        public static List<string> Differences<TRecord>(TRecord? before, TRecord? after) where TRecord : class
        {
            JsonObject left = before == null ? new JsonObject() : ToJson(before);
            JsonObject right = after == null ? new JsonObject() : ToJson(after);
            SortedSet<string> keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string key in left.Select(p => p.Key).Union(right.Select(p => p.Key)))
            {
                if (string.Equals(key, "id", StringComparison.OrdinalIgnoreCase)) continue;
                if (!JsonNode.DeepEquals(left[key], right[key])) keys.Add(key);
            }

            return keys.ToList();
        }

        /// <summary>
        /// A copy of <paramref name="current"/> with the named fields taken from <paramref name="after"/> (a field
        /// <paramref name="after"/> does not store is removed). Neither argument is changed.
        /// </summary>
        /// <typeparam name="TRecord">The record type.</typeparam>
        /// <param name="current">The record as stored now.</param>
        /// <param name="after">The record holding the new values.</param>
        /// <param name="fields">The field names, as <see cref="Differences{TRecord}"/> returns them.</param>
        /// <returns>The merged copy.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">A value does not fit its field.</exception>
        public static TRecord Merge<TRecord>(TRecord current, TRecord after, IEnumerable<string> fields) where TRecord : class
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            if (after == null) throw new ArgumentNullException(nameof(after));
            if (fields == null) throw new ArgumentNullException(nameof(fields));
            JsonObject merged = ToJson(current);
            JsonObject source = ToJson(after);
            foreach (string field in fields)
            {
                if (string.Equals(field, "id", StringComparison.OrdinalIgnoreCase)) continue;
                if (source.TryGetPropertyValue(field, out JsonNode? value)) merged[field] = value?.DeepClone();
                else merged.Remove(field);
            }

            try
            {
                return merged.Deserialize<TRecord>(ConfigJson.ReadOptions) ?? throw new ArgumentException("The merged record is empty.", nameof(after));
            }
            catch (JsonException ex)
            {
                throw new ArgumentException("A changed value does not fit its field: " + ex.Message, nameof(after), ex);
            }
        }

        /// <summary>
        /// A deep copy of a record (every stored field), for example the version a form opened with.
        /// </summary>
        /// <typeparam name="TRecord">The record type.</typeparam>
        /// <param name="record">The record.</param>
        /// <returns>The copy.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
        public static TRecord Copy<TRecord>(TRecord record) where TRecord : class
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return ConfigJson.Deserialize<TRecord>(ConfigJson.Serialize(record))!;
        }

        #endregion

        #region Private-Methods

        private static JsonObject ToJson<TRecord>(TRecord record) where TRecord : class
        {
            return JsonSerializer.SerializeToNode(record, ConfigJson.WriteOptions) as JsonObject ?? new JsonObject();
        }

        #endregion
    }
}
