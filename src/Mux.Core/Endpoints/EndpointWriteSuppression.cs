namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Writes this process made to an <c>endpoints.json</c> through <see cref="EndpointStore"/> on behalf of a caller
    /// that reports the change itself (the sync engine), so this process's <see cref="EndpointsFileWatcher"/> does not
    /// raise a second event for it. An entry is the file path and the list hash written; the watcher consumes the entry
    /// when the file it reads hashes the same. Entries expire after <see cref="Lifetime"/> so a write the watcher never
    /// saw cannot hide a later change. Other processes are not affected: their watchers still report the write.
    /// Thread safety: safe for concurrent use.
    /// </summary>
    internal static class EndpointWriteSuppression
    {
        internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

        private static readonly object _Sync = new object();
        private static readonly List<SuppressedWrite> _Entries = new List<SuppressedWrite>();
        private static long _Sequence;

        internal static void Register(string filePath, string listHash)
        {
            if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(listHash)) return;
            string key = Key(filePath);
            lock (_Sync)
            {
                Prune();
                _Sequence++;
                _Entries.Add(new SuppressedWrite(key, listHash, DateTime.UtcNow + Lifetime, _Sequence));
            }
        }

        internal static bool TryConsume(string filePath, string listHash)
        {
            if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(listHash)) return false;
            string key = Key(filePath);
            lock (_Sync)
            {
                Prune();
                int index = _Entries.FindIndex(e => string.Equals(e.Path, key, StringComparison.Ordinal) && string.Equals(e.Hash, listHash, StringComparison.Ordinal));
                if (index < 0) return false;

                // Every write up to and including the matched one has been seen.
                long seen = _Entries[index].Sequence;
                _Entries.RemoveAll(e => string.Equals(e.Path, key, StringComparison.Ordinal) && e.Sequence <= seen);
                return true;
            }
        }

        private static void Prune()
        {
            DateTime now = DateTime.UtcNow;
            _Entries.RemoveAll(e => e.ExpiresUtc <= now);
        }

        private static string Key(string filePath)
        {
            string full = Path.GetFullPath(filePath);
            return OperatingSystem.IsWindows() ? full.ToLowerInvariant() : full;
        }
    }
}
