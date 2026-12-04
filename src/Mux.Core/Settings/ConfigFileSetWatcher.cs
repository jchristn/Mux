namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using Mux.Core.Observability;

    /// <summary>
    /// Watches a fixed set of file names in one directory and reports which of them changed, by any writer: this
    /// process, another process, or a hand edit. It is the engine under <see cref="ConfigFileWatcher"/> and
    /// <see cref="Mux.Core.Endpoints.EndpointsFileWatcher"/>, modeled on <see cref="Mux.Core.Sessions.SessionStoreWatcher"/>:
    /// native file-system events give low latency, a metadata poll (length and last write time) catches what native
    /// events miss or when no native watcher can be set up, and a debounce collapses a burst (the temp-file-plus-rename
    /// of an atomic save, an editor's several writes) into one report. The batch is flushed one debounce interval after
    /// its first event, so continuous writes cannot postpone a report indefinitely.
    /// <para>Thread safety: safe for concurrent use. <see cref="FilesChanged"/> is raised on a timer thread, never
    /// under the internal lock, and never concurrently with itself.</para>
    /// </summary>
    internal sealed class ConfigFileSetWatcher : IDisposable
    {
        private readonly string _Directory;
        private readonly HashSet<string> _Names;
        private readonly TimeSpan _DebounceInterval;
        private readonly int _PollMilliseconds;
        private readonly bool _UseNativeWatcher;
        private readonly object _Sync = new object();
        private readonly object _RaiseSync = new object();
        private readonly HashSet<string> _Pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FileStamp> _Known = new Dictionary<string, FileStamp>(StringComparer.OrdinalIgnoreCase);
        private readonly Timer _Debounce;
        private readonly Timer _Poll;
        private FileSystemWatcher? _Watcher;
        private bool _Started;
        private bool _Disposed;

        internal ConfigFileSetWatcher(string directory, IEnumerable<string> fileNames, int debounceMilliseconds, bool useNativeWatcher, int pollMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A directory is required.", nameof(directory));
            if (fileNames == null) throw new ArgumentNullException(nameof(fileNames));
            _Directory = directory;
            _Names = new HashSet<string>(fileNames.Where(n => !string.IsNullOrWhiteSpace(n)), StringComparer.OrdinalIgnoreCase);
            if (_Names.Count == 0) throw new ArgumentException("At least one file name is required.", nameof(fileNames));
            _DebounceInterval = TimeSpan.FromMilliseconds(Math.Clamp(debounceMilliseconds, 25, 10000));
            _PollMilliseconds = Math.Clamp(pollMilliseconds, 50, 60000);
            _UseNativeWatcher = useNativeWatcher;
            _Debounce = new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
            _Poll = new Timer(OnPoll, null, Timeout.Infinite, Timeout.Infinite);
        }

        // Raised with the names (as configured) of the files that changed since the last report.
        internal event Action<List<string>>? FilesChanged;

        internal string Directory => _Directory;

        // Records the current state of every watched file as the baseline (no report for it) and starts watching. The
        // directory need not exist: the poll notices it appearing, and the native watcher is set up once it does.
        internal void Start()
        {
            lock (_Sync)
            {
                if (_Disposed || _Started) return;
                _Started = true;
                foreach (string name in _Names) _Known[name] = Stamp(name);
                TryStartNativeWatcher();
                _Poll.Change(_PollMilliseconds, _PollMilliseconds);
            }
        }

        // Treats a file as changed now (used by tests and by callers that know they changed it).
        internal void Enqueue(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return;
            string name = Path.GetFileName(fileName);
            lock (_Sync)
            {
                if (_Disposed || !_Names.Contains(name)) return;
                bool schedule = _Pending.Count == 0;
                _Pending.Add(name);
                if (schedule) _Debounce.Change(_DebounceInterval, Timeout.InfiniteTimeSpan);
            }
        }

        public void Dispose()
        {
            lock (_Sync)
            {
                if (_Disposed) return;
                _Disposed = true;
                try { _Poll.Dispose(); } catch (Exception) { }
                try { _Debounce.Dispose(); } catch (Exception) { }
                StopNativeWatcher();
            }
        }

        private void TryStartNativeWatcher()
        {
            if (!_UseNativeWatcher || _Watcher != null || !System.IO.Directory.Exists(_Directory)) return;
            try
            {
                FileSystemWatcher watcher = new FileSystemWatcher(_Directory)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    IncludeSubdirectories = false
                };
                watcher.Created += OnFileEvent;
                watcher.Changed += OnFileEvent;
                watcher.Deleted += OnFileEvent;
                watcher.Renamed += OnFileRenamed;
                watcher.Error += OnWatcherError;
                _Watcher = watcher;
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception)
            {
                StopNativeWatcher();
            }
        }

        private void StopNativeWatcher()
        {
            if (_Watcher == null) return;
            try { _Watcher.EnableRaisingEvents = false; } catch (Exception) { }
            try { _Watcher.Dispose(); } catch (Exception) { }
            _Watcher = null;
        }

        private FileStamp Stamp(string name)
        {
            try
            {
                return FileStamp.Of(Path.Combine(_Directory, name));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return FileStamp.Missing;
            }
        }

        private void OnFileEvent(object sender, FileSystemEventArgs e)
        {
            Enqueue(e.Name ?? e.FullPath);
        }

        private void OnFileRenamed(object sender, RenamedEventArgs e)
        {
            // An atomic save renames a temporary file onto the watched name: the destination is what matters. The old
            // name covers a watched file renamed away.
            Enqueue(e.Name ?? e.FullPath);
            Enqueue(e.OldName ?? e.OldFullPath);
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            // The native buffer overflowed or the directory went away; the poll keeps reporting, and the native watcher
            // is set up again on the next poll that finds the directory.
            lock (_Sync)
            {
                if (_Disposed) return;
                StopNativeWatcher();
            }
        }

        private void OnPoll(object? state)
        {
            lock (_Sync)
            {
                if (_Disposed) return;
                TryStartNativeWatcher();
                foreach (string name in _Names)
                {
                    FileStamp current = Stamp(name);
                    if (_Known.TryGetValue(name, out FileStamp? previous) && previous.Equals(current)) continue;
                    _Known[name] = current;
                    bool schedule = _Pending.Count == 0;
                    _Pending.Add(name);
                    if (schedule) _Debounce.Change(_DebounceInterval, Timeout.InfiniteTimeSpan);
                }
            }
        }

        private void OnDebounceElapsed(object? state)
        {
            // One flush at a time, so handlers see reports in order and never run concurrently.
            lock (_RaiseSync)
            {
                List<string> names;
                lock (_Sync)
                {
                    if (_Disposed || _Pending.Count == 0) return;
                    names = _Pending.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                    _Pending.Clear();

                    // Move the poll baseline forward so the poll does not report the same change again.
                    foreach (string name in names) _Known[name] = Stamp(name);
                }

                foreach (string name in names) MuxConfigTelemetry.RecordFileChange(name);
                try
                {
                    FilesChanged?.Invoke(names);
                }
                catch (Exception)
                {
                    // A handler must never break the watcher.
                }
            }
        }
    }
}
