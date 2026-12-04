namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;

    /// <summary>
    /// What one configuration mutations call changed: the operation, where it came from, the ids (or keys) of the
    /// records it added, changed, or removed, the hash of the whole file before and after, and what was saved.
    /// <para>Thread safety: not thread safe; treat an instance as read-only once returned.</para>
    /// </summary>
    /// <typeparam name="TSaved">What was saved: the record list, or the entry map.</typeparam>
    public sealed class ConfigChangeSet<TSaved> where TSaved : class
    {
        #region Public-Members

        /// <summary>The operation.</summary>
        public ConfigChangeKindEnum Kind { get; set; }

        /// <summary>Where the change came from.</summary>
        public EndpointChangeOriginEnum Origin { get; set; }

        /// <summary>The record type, for example <c>MCP server</c>. Never null.</summary>
        public string RecordKind { get; set; } = string.Empty;

        /// <summary>
        /// The ids (for keyed entries, the keys) of the records added, changed, or removed, in file order with removed
        /// ones last. Empty when no record changed. Never null.
        /// </summary>
        public List<string> Ids { get; set; } = new List<string>();

        /// <summary>The hash of the whole file before the change.</summary>
        public string BeforeHash { get; set; } = string.Empty;

        /// <summary>The hash of the whole file after the change; equal to <see cref="BeforeHash"/> when nothing changed.</summary>
        public string AfterHash { get; set; } = string.Empty;

        /// <summary>When the change was saved, UTC.</summary>
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;

        /// <summary>The records or entries as saved after the change, secrets included. Null only before it is set.</summary>
        public TSaved? Saved { get; set; }

        /// <summary>True when the operation changed the file.</summary>
        public bool Changed => !string.Equals(BeforeHash, AfterHash, StringComparison.Ordinal);

        #endregion
    }
}
