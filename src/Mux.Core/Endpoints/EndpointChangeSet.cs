namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// What one <see cref="EndpointMutations"/> call changed: the operation, where it came from, the endpoints and
    /// field keys it touched, and the hash of the whole endpoint list before and after, so a watcher can recognize the
    /// file it just wrote and the sync engine can record the change without diffing.
    /// <para>Thread safety: not thread safe; treat an instance as read-only once returned.</para>
    /// </summary>
    public sealed class EndpointChangeSet
    {
        #region Public-Members

        /// <summary>The operation.</summary>
        public EndpointChangeKindEnum Kind { get; set; }

        /// <summary>Where the change came from.</summary>
        public EndpointChangeOriginEnum Origin { get; set; }

        /// <summary>
        /// True when the write raised no <see cref="EndpointsFileWatcher"/> event in this process (see
        /// <see cref="EndpointMutations.SuppressFileEvents"/>); the caller reports the change from this change set.
        /// </summary>
        public bool FileEventSuppressed { get; set; }

        /// <summary>The ids of the endpoints added, changed, or removed, in list order. Never null.</summary>
        public List<string> EndpointIds { get; set; } = new List<string>();

        /// <summary>
        /// The JSON field keys (for example <c>model</c>, <c>apiKey</c>) whose stored value changed on any of
        /// <see cref="EndpointIds"/>, sorted and distinct. An added or removed endpoint contributes every field it
        /// stores. Empty when the operation changed nothing. Never null.
        /// </summary>
        public List<string> FieldKeys { get; set; } = new List<string>();

        /// <summary>The hash of the whole endpoint list before the change (see <see cref="EndpointFields.ListHash"/>).</summary>
        public string BeforeHash { get; set; } = string.Empty;

        /// <summary>The hash of the whole endpoint list after the change; equal to <see cref="BeforeHash"/> when nothing changed.</summary>
        public string AfterHash { get; set; } = string.Empty;

        /// <summary>When the change was saved, UTC.</summary>
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;

        /// <summary>The endpoints as saved after the change, including secrets. Never null.</summary>
        public List<EndpointConfig> Endpoints { get; set; } = new List<EndpointConfig>();

        /// <summary>True when the operation changed the file.</summary>
        public bool Changed => !string.Equals(BeforeHash, AfterHash, StringComparison.Ordinal);

        #endregion
    }
}
