namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Watches <c>endpoints.json</c> in a configuration directory and raises <see cref="Changed"/> whenever the endpoint
    /// list on disk changes, whoever wrote it: a surface in this process, another process, or a hand edit. Modeled on
    /// <see cref="Mux.Core.Sessions.SessionStoreWatcher"/>: native file events, a one-second metadata poll for anything
    /// they miss, and a debounce (default 150 ms) that collapses a burst of writes into one event. The file is only read,
    /// never written. An event is raised only when the list itself changed (its <see cref="EndpointFields.ListHash"/>
    /// differs), when the file is removed, or when it stops parsing; a write that leaves the list as it was raises
    /// nothing. A write made through <see cref="EndpointStore"/> with file events suppressed (see
    /// <see cref="EndpointMutations.SuppressFileEvents"/>) raises nothing in this process either.
    /// <para>Thread safety: safe for concurrent use. <see cref="Changed"/> is raised on a timer thread, one event at a
    /// time; a UI consumer must marshal to its own thread. Handlers must not throw.</para>
    /// </summary>
    public sealed class EndpointsFileWatcher : IDisposable
    {
        #region Public-Members

        /// <summary>The configuration directory watched.</summary>
        public string ConfigDirectory { get; }

        /// <summary>The full path of the endpoints file watched.</summary>
        public string FilePath { get; }

        #endregion

        #region Private-Members

        private readonly ConfigFileSetWatcher _Files;
        private readonly object _Sync = new object();
        private Dictionary<string, string> _Revisions = new Dictionary<string, string>(StringComparer.Ordinal);
        private string _ListHash = string.Empty;
        private bool _Exists;
        private int _ReadRetries;

        #endregion

        #region Public-Events

        /// <summary>Raised when the endpoint list on disk changed. Carries ids and the change kind, never secrets.</summary>
        public event EventHandler<EndpointsChangedEventArgs>? Changed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate a watcher over a configuration directory. Call <see cref="Start"/> to begin.
        /// </summary>
        /// <param name="configDirectory">The configuration directory, for example from <see cref="Settings.ConfigDirectory.Resolve"/>.
        /// It need not exist yet.</param>
        /// <param name="debounceMilliseconds">How long to collect a burst of file events before reading the file, in
        /// milliseconds. Clamped to 25 through 10,000. Default 150.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public EndpointsFileWatcher(string configDirectory, int debounceMilliseconds = 150)
            : this(configDirectory, debounceMilliseconds, true, 1000)
        {
        }

        internal EndpointsFileWatcher(string configDirectory, int debounceMilliseconds, bool useNativeWatcher, int pollMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("A configuration directory is required.", nameof(configDirectory));
            ConfigDirectory = configDirectory;
            FilePath = Path.Combine(configDirectory, EndpointStore.FileName);
            _Files = new ConfigFileSetWatcher(configDirectory, new[] { EndpointStore.FileName }, debounceMilliseconds, useNativeWatcher, pollMilliseconds);
            _Files.FilesChanged += names => Evaluate();
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Begin watching. The list on disk now is the baseline and raises nothing. Calling it again has no effect.
        /// </summary>
        public void Start()
        {
            lock (_Sync)
            {
                try
                {
                    ReadSnapshot(out bool exists, out List<EndpointConfig>? endpoints);
                    _Exists = exists;
                    if (endpoints != null)
                    {
                        _Revisions = Revisions(endpoints);
                        _ListHash = EndpointFields.ListHash(endpoints);
                    }
                }
                catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    // An unreadable baseline: the first readable list is reported in full.
                    _Exists = File.Exists(FilePath);
                }
            }

            _Files.Start();
        }

        /// <summary>Stop watching and release resources. Safe to call more than once.</summary>
        public void Dispose()
        {
            _Files.Dispose();
        }

        #endregion

        #region Internal-Methods

        // Reads the file now and raises an event when the list changed (used by tests to skip the native watcher).
        internal void Evaluate()
        {
            EndpointsChangedEventArgs? args;
            lock (_Sync)
            {
                args = Compare();
            }

            if (args == null) return;
            try
            {
                Changed?.Invoke(this, args);
            }
            catch (Exception)
            {
                // A handler must never break the watcher.
            }
        }

        #endregion

        #region Private-Methods

        private EndpointsChangedEventArgs? Compare()
        {
            bool exists;
            List<EndpointConfig>? endpoints;
            try
            {
                ReadSnapshot(out exists, out endpoints);
            }
            catch (JsonException)
            {
                // Keep the last good list, so the event after the file is fixed names what changed since then.
                _Exists = true;
                return new EndpointsChangedEventArgs { Change = ConfigFileChangeKindEnum.Invalid };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Another writer holds the file (Windows) or it is briefly unreadable: look again after the debounce, a
                // bounded number of times; the poll reports the next change after that.
                if (++_ReadRetries <= 20) _Files.Enqueue(EndpointStore.FileName);
                return null;
            }

            _ReadRetries = 0;
            if (!exists)
            {
                if (!_Exists) return null;
                EndpointsChangedEventArgs removed = new EndpointsChangedEventArgs
                {
                    Change = ConfigFileChangeKindEnum.Removed,
                    EndpointIds = _Revisions.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList()
                };
                _Exists = false;
                _Revisions = new Dictionary<string, string>(StringComparer.Ordinal);
                _ListHash = string.Empty;
                return removed;
            }

            List<EndpointConfig> list = endpoints ?? new List<EndpointConfig>();
            string hash = EndpointFields.ListHash(list);
            bool sameList = _Exists && string.Equals(hash, _ListHash, StringComparison.Ordinal);
            bool suppressed = !sameList && EndpointWriteSuppression.TryConsume(FilePath, hash);
            Dictionary<string, string> revisions = Revisions(list);
            List<string> ids = ChangedIds(_Revisions, revisions);
            _Exists = true;
            _Revisions = revisions;
            _ListHash = hash;
            if (sameList || suppressed) return null;

            return new EndpointsChangedEventArgs
            {
                Change = ConfigFileChangeKindEnum.Changed,
                EndpointIds = ids,
                ListHash = hash
            };
        }

        // Reads endpoints.json without writing it (unlike EndpointStore.Load, which assigns missing ids). A blank file is
        // an empty list. JsonException, IOException, and UnauthorizedAccessException propagate.
        private void ReadSnapshot(out bool exists, out List<EndpointConfig>? endpoints)
        {
            endpoints = null;
            exists = false;
            string json;
            try
            {
                if (!File.Exists(FilePath)) return;
                json = AtomicFile.ReadAllTextShared(FilePath);
            }
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
            {
                // Removed between the existence check and the read.
                return;
            }

            exists = true;
            if (string.IsNullOrWhiteSpace(json))
            {
                endpoints = new List<EndpointConfig>();
                return;
            }

            EndpointsFile file = ConfigJson.Deserialize<EndpointsFile>(json) ?? new EndpointsFile();
            endpoints = file.Endpoints ?? new List<EndpointConfig>();
            endpoints.RemoveAll(e => e == null);
        }

        private static Dictionary<string, string> Revisions(List<EndpointConfig> endpoints)
        {
            Dictionary<string, string> revisions = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (EndpointConfig endpoint in endpoints)
            {
                if (!string.IsNullOrEmpty(endpoint.Id) && !revisions.ContainsKey(endpoint.Id!))
                {
                    revisions[endpoint.Id!] = EndpointFields.Revision(endpoint);
                }
            }

            return revisions;
        }

        private static List<string> ChangedIds(Dictionary<string, string> before, Dictionary<string, string> after)
        {
            SortedSet<string> ids = new SortedSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> entry in after)
            {
                if (!before.TryGetValue(entry.Key, out string? revision) || !string.Equals(revision, entry.Value, StringComparison.Ordinal))
                {
                    ids.Add(entry.Key);
                }
            }

            foreach (string id in before.Keys)
            {
                if (!after.ContainsKey(id)) ids.Add(id);
            }

            return ids.ToList();
        }

        #endregion
    }
}
