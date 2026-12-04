namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Helpers;
    using Mux.Core.Models;
    using Mux.Core.Observability;
    using Mux.Core.Settings;

    /// <summary>
    /// Loads, normalizes, and saves <c>endpoints.json</c>, the one place that writes it. Every load-modify-save holds
    /// the cross-process <see cref="EndpointsFileLock"/> (<c>endpoints.lock</c> in the same directory). A save copies
    /// every endpoint with <see cref="EndpointConfig.Clone"/>, so no field is dropped (fields from newer versions
    /// included); fills in headers and quirks; keeps exactly one default; mints an <c>ep_</c> id for an endpoint
    /// without one and re-mints the later of two equal ids. A save is refused while the file on disk does not parse,
    /// so a caller that turned the parse error into an empty list can never wipe the user's endpoints. Change endpoints
    /// through <see cref="EndpointMutations"/>; <see cref="Save"/> replaces the whole list.
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    public sealed class EndpointStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "endpoints.json";

        /// <summary>The name of the id index (see <see cref="EndpointIdIndexFile"/>) inside the configuration directory.</summary>
        public const string IdIndexFileName = "endpoints.ids.json";

        /// <summary>The full path of the endpoints file.</summary>
        public string FilePath => PathOf(FileName);

        /// <summary>
        /// How long a write waits for another holder of the lock. Default 10 seconds; clamped to 100 milliseconds
        /// through 5 minutes.
        /// </summary>
        public TimeSpan LockTimeout
        {
            get => _LockTimeout;
            set => _LockTimeout = TimeSpan.FromMilliseconds(Math.Clamp(value.TotalMilliseconds, 100, 300000));
        }

        #endregion

        #region Private-Members

        private TimeSpan _LockTimeout = TimeSpan.FromSeconds(10);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public EndpointStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the endpoints as stored. When an endpoint has no id (a file from an older version or a hand edit) or
        /// shares one, ids are assigned and saved first, under the lock, so every reader sees the same ids; nothing
        /// else is normalized. If that save cannot happen (the lock is busy or the directory is read-only), the list is
        /// returned as stored.
        /// </summary>
        /// <returns>The endpoints; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        public List<EndpointConfig> Load()
        {
            List<EndpointConfig> endpoints = ReadList();
            if (!NeedsIds(endpoints)) return endpoints;
            try
            {
                return EnsureIds();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is TimeoutException)
            {
                return endpoints;
            }
        }

        /// <summary>
        /// Load the endpoints as stored (see <see cref="Load"/>).
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoints; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<EndpointConfig>> LoadAsync(CancellationToken token)
        {
            List<EndpointConfig> endpoints = (await ReadFileAsync(token).ConfigureAwait(false)).Endpoints ?? new List<EndpointConfig>();
            if (!NeedsIds(endpoints)) return endpoints;
            try
            {
                return await EnsureIdsAsync(token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is TimeoutException)
            {
                return endpoints;
            }
        }

        /// <summary>
        /// Give every endpoint a unique id and save the file if that changed it, under the lock. Ids come from the id
        /// index when the name is known there (so ids survive a downgrade that dropped them), else are minted. Only the
        /// ids are added to the file; nothing else in it is rewritten (so a field the user left out stays out).
        /// </summary>
        /// <returns>The endpoints as stored, with ids.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<EndpointConfig> EnsureIds()
        {
            using (EndpointsFileLock held = EndpointsFileLock.Acquire(ConfigDirectory, LockTimeout))
            {
                string json = File.Exists(FilePath) ? AtomicFile.ReadAllTextShared(FilePath) : string.Empty;
                List<EndpointConfig> endpoints = Parse(json).Endpoints ?? new List<EndpointConfig>();
                if (!AssignIds(endpoints, ReadIndex())) return endpoints;
                WriteIdsLocked(json, endpoints);
                return endpoints;
            }
        }

        /// <summary>
        /// Give every endpoint a unique id (see <see cref="EnsureIds"/>).
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoints as stored, with ids.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<EndpointConfig>> EnsureIdsAsync(CancellationToken token)
        {
            using (EndpointsFileLock held = await EndpointsFileLock.AcquireAsync(ConfigDirectory, LockTimeout, token).ConfigureAwait(false))
            {
                string json = File.Exists(FilePath) ? await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false) : string.Empty;
                List<EndpointConfig> endpoints = Parse(json).Endpoints ?? new List<EndpointConfig>();
                if (!AssignIds(endpoints, ReadIndex())) return endpoints;
                WriteIdsLocked(json, endpoints);
                return endpoints;
            }
        }

        /// <summary>
        /// Replace the stored endpoints with <paramref name="endpoints"/>, normalized, under the lock. The list passed
        /// in is not changed. Prefer <see cref="EndpointMutations"/>: a whole list built from an earlier read overwrites
        /// changes made since.
        /// </summary>
        /// <param name="endpoints">The endpoints to persist; null entries are skipped.</param>
        /// <returns>The endpoints as saved, with their ids.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<EndpointConfig> Save(List<EndpointConfig> endpoints)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            return Update(current =>
            {
                List<EndpointConfig> replacement = endpoints.ToList();
                current.Clear();
                current.AddRange(replacement);
            });
        }

        /// <summary>
        /// Replace the stored endpoints (see <see cref="Save"/>).
        /// </summary>
        /// <param name="endpoints">The endpoints to persist; null entries are skipped.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoints as saved, with their ids.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<List<EndpointConfig>> SaveAsync(List<EndpointConfig> endpoints, CancellationToken token)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            return UpdateAsync(current =>
            {
                List<EndpointConfig> replacement = endpoints.ToList();
                current.Clear();
                current.AddRange(replacement);
            }, token);
        }

        /// <summary>
        /// Apply a change to the endpoints on disk under the lock: load the file (with ids assigned), let
        /// <paramref name="change"/> edit the list in place, then normalize and save it. Nothing is written when the
        /// change throws or leaves the file as it was.
        /// </summary>
        /// <param name="change">Edits the current endpoints in place. Runs under the lock; keep it short and never call
        /// back into this store from it.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<EndpointConfig> Update(Action<List<EndpointConfig>> change)
        {
            return Update(change, false);
        }

        /// <summary>
        /// Apply a change to the endpoints on disk under the lock (see <see cref="Update(Action{List{EndpointConfig}})"/>),
        /// optionally without an <see cref="EndpointsFileWatcher"/> event in this process for the write. Suppress only
        /// when the caller reports the change itself (the sync engine): other processes still see the write.
        /// </summary>
        /// <param name="change">Edits the current endpoints in place. Runs under the lock.</param>
        /// <param name="suppressFileEvents">True to keep this process's watchers from raising an event for the write.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<EndpointConfig> Update(Action<List<EndpointConfig>> change, bool suppressFileEvents)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            long started = Stopwatch.GetTimestamp();
            Activity? span = MuxConfigTelemetry.StartWrite(FileName);
            bool written;
            List<EndpointConfig> saved;
            try
            {
                using (EndpointsFileLock held = EndpointsFileLock.Acquire(ConfigDirectory, LockTimeout))
                {
                    EnsureSeeded();
                    EndpointsFile file = ReadFile();
                    saved = ApplyLocked(file, change, suppressFileEvents, out written);
                }
            }
            catch (Exception e)
            {
                MuxConfigTelemetry.RecordWrite(span, FileName, MuxConfigTelemetry.OutcomeOf(e), started);
                throw;
            }

            MuxConfigTelemetry.RecordWrite(span, FileName, written ? MuxConfigTelemetry.OutcomeWritten : MuxConfigTelemetry.OutcomeUnchanged, started);
            return saved;
        }

        /// <summary>
        /// Apply a change to the endpoints on disk under the lock (see <see cref="Update(Action{List{EndpointConfig}})"/>).
        /// </summary>
        /// <param name="change">Edits the current endpoints in place. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<List<EndpointConfig>> UpdateAsync(Action<List<EndpointConfig>> change, CancellationToken token)
        {
            return UpdateAsync(change, false, token);
        }

        /// <summary>
        /// Apply a change to the endpoints on disk under the lock, optionally without a watcher event in this process
        /// (see <see cref="Update(Action{List{EndpointConfig}}, bool)"/>).
        /// </summary>
        /// <param name="change">Edits the current endpoints in place. Runs under the lock.</param>
        /// <param name="suppressFileEvents">True to keep this process's watchers from raising an event for the write.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<EndpointConfig>> UpdateAsync(Action<List<EndpointConfig>> change, bool suppressFileEvents, CancellationToken token)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            long started = Stopwatch.GetTimestamp();
            Activity? span = MuxConfigTelemetry.StartWrite(FileName);
            bool written;
            List<EndpointConfig> saved;
            try
            {
                using (EndpointsFileLock held = await EndpointsFileLock.AcquireAsync(ConfigDirectory, LockTimeout, token).ConfigureAwait(false))
                {
                    EnsureSeeded();
                    EndpointsFile file = await ReadFileAsync(token).ConfigureAwait(false);
                    saved = ApplyLocked(file, change, suppressFileEvents, out written);
                }
            }
            catch (Exception e)
            {
                MuxConfigTelemetry.RecordWrite(span, FileName, MuxConfigTelemetry.OutcomeOf(e), started);
                throw;
            }

            MuxConfigTelemetry.RecordWrite(span, FileName, written ? MuxConfigTelemetry.OutcomeWritten : MuxConfigTelemetry.OutcomeUnchanged, started);
            return saved;
        }

        /// <summary>
        /// Normalize a list for persistence: deep copies with headers and quirks filled in, exactly one default (the
        /// first flagged, else the first endpoint), and unique ids. An endpoint without an id takes the id its name has
        /// in <paramref name="current"/> when that id is free, else a new one; the later of two equal ids is re-minted.
        /// </summary>
        /// <param name="endpoints">The endpoints to normalize; null entries are skipped. Not changed.</param>
        /// <param name="current">The endpoints on disk now, used to keep ids across saves that lost them; may be empty.</param>
        /// <returns>The normalized copies.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static List<EndpointConfig> Normalize(List<EndpointConfig> endpoints, List<EndpointConfig> current)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            if (current == null) throw new ArgumentNullException(nameof(current));

            Dictionary<string, string> idsByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (EndpointConfig existing in current)
            {
                if (existing != null && !string.IsNullOrEmpty(existing.Id) && !idsByName.ContainsKey(existing.Name))
                {
                    idsByName[existing.Name] = existing.Id!;
                }
            }

            List<EndpointConfig> normalized = new List<EndpointConfig>();
            bool defaultAssigned = false;
            foreach (EndpointConfig endpoint in endpoints)
            {
                if (endpoint == null) continue;

                EndpointConfig copy = endpoint.Clone();
                copy.Headers ??= new Dictionary<string, string>();
                copy.Quirks ??= Defaults.QuirksForAdapter(copy.AdapterType);
                if (copy.IsDefault)
                {
                    if (defaultAssigned) copy.IsDefault = false;
                    defaultAssigned = true;
                }

                normalized.Add(copy);
            }

            AssignIds(normalized, idsByName);
            if (normalized.Count > 0 && !defaultAssigned)
            {
                normalized[0].IsDefault = true;
            }

            return normalized;
        }

        #endregion

        #region Private-Methods

        private List<EndpointConfig> ApplyLocked(EndpointsFile file, Action<List<EndpointConfig>> change, bool suppressFileEvents, out bool written)
        {
            written = false;
            List<EndpointConfig> current = file.Endpoints ?? new List<EndpointConfig>();
            AssignIds(current, ReadIndex());
            string before = ConfigJson.Serialize(current);
            List<EndpointConfig> working = current.Select(e => e.Clone()).ToList();
            change(working);
            List<EndpointConfig> normalized = Normalize(working, current);
            if (string.Equals(before, ConfigJson.Serialize(normalized), StringComparison.Ordinal) && File.Exists(FilePath))
            {
                return normalized;
            }

            // Registered before the write, so a watcher can never read the file before it knows to stay quiet.
            if (suppressFileEvents) EndpointWriteSuppression.Register(FilePath, EndpointFields.ListHash(normalized));
            WriteLocked(file, normalized);
            written = true;
            return normalized;
        }

        private void WriteLocked(EndpointsFile file, List<EndpointConfig> endpoints)
        {
            ConfigJson.WriteFile(FilePath, new EndpointsFile { Endpoints = endpoints, ExtensionData = file.ExtensionData });
            WriteIndex(endpoints);
        }

        // Adds the ids to the file's own JSON, leaving every other value as the user wrote it. Endpoint objects map to
        // the parsed list in order (Parse drops only null entries).
        private void WriteIdsLocked(string json, List<EndpointConfig> endpoints)
        {
            JsonNode? root = JsonNode.Parse(json, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            JsonArray? array = null;
            if (root is JsonObject obj)
            {
                foreach (KeyValuePair<string, JsonNode?> property in obj)
                {
                    if (string.Equals(property.Key, "endpoints", StringComparison.OrdinalIgnoreCase)) array = property.Value as JsonArray;
                }
            }

            List<JsonObject> items = array == null ? new List<JsonObject>() : array.OfType<JsonObject>().ToList();
            if (root == null || items.Count != endpoints.Count || array!.Count(n => n != null) != items.Count)
            {
                WriteLocked(Parse(json), endpoints);
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                foreach (string key in items[i].Select(p => p.Key).Where(k => string.Equals(k, "id", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    items[i].Remove(key);
                }

                items[i]["id"] = endpoints[i].Id;
            }

            AtomicFile.WriteAllText(FilePath, root.ToJsonString(ConfigJson.WriteOptions));
            WriteIndex(endpoints);
        }

        private void WriteIndex(List<EndpointConfig> endpoints)
        {
            Dictionary<string, string> index = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (EndpointConfig endpoint in endpoints)
            {
                string key = endpoint.Name.ToLowerInvariant();
                if (!string.IsNullOrEmpty(endpoint.Id) && !index.ContainsKey(key)) index[key] = endpoint.Id!;
            }

            try
            {
                ConfigJson.WriteFile(PathOf(IdIndexFileName), new EndpointIdIndexFile { Ids = index });
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // The index only helps after a downgrade; endpoints.json itself was saved.
            }
        }

        private Dictionary<string, string> ReadIndex()
        {
            try
            {
                Dictionary<string, string>? ids = ConfigJson.ReadFile<EndpointIdIndexFile>(PathOf(IdIndexFileName))?.Ids;
                return ids == null
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(ids, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private List<EndpointConfig> ReadList()
        {
            return ReadFile().Endpoints ?? new List<EndpointConfig>();
        }

        private EndpointsFile ReadFile()
        {
            if (!File.Exists(FilePath)) return new EndpointsFile();
            return Parse(AtomicFile.ReadAllTextShared(FilePath));
        }

        private async Task<EndpointsFile> ReadFileAsync(CancellationToken token)
        {
            if (!File.Exists(FilePath)) return new EndpointsFile();
            return Parse(await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false));
        }

        private EndpointsFile Parse(string json)
        {
            // Tolerate an empty read: even with atomic writes, a reader can momentarily observe a just-created file as
            // empty, and an empty file simply means "no endpoints yet".
            if (string.IsNullOrWhiteSpace(json)) return new EndpointsFile();
            try
            {
                EndpointsFile file = ConfigJson.Deserialize<EndpointsFile>(json) ?? new EndpointsFile();
                file.Endpoints?.RemoveAll(e => e == null);
                return file;
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(FilePath, ex);
            }
        }

        private static bool NeedsIds(List<EndpointConfig> endpoints)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (EndpointConfig endpoint in endpoints)
            {
                if (string.IsNullOrEmpty(endpoint.Id) || !seen.Add(endpoint.Id!)) return true;
            }

            return false;
        }

        // Gives every endpoint a unique id in place: a missing id comes from knownIds by name when free, else is minted,
        // and the later of two equal ids is re-minted. Returns true when anything changed.
        private static bool AssignIds(List<EndpointConfig> endpoints, Dictionary<string, string> knownIds)
        {
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            foreach (EndpointConfig endpoint in endpoints)
            {
                if (!string.IsNullOrEmpty(endpoint.Id)) used.Add(endpoint.Id!);
            }

            bool changed = false;
            HashSet<string> claimed = new HashSet<string>(StringComparer.Ordinal);
            foreach (EndpointConfig endpoint in endpoints)
            {
                if (!string.IsNullOrEmpty(endpoint.Id) && claimed.Add(endpoint.Id!)) continue;

                string? id = null;
                if (string.IsNullOrEmpty(endpoint.Id) && knownIds.TryGetValue(endpoint.Name, out string? known) && !used.Contains(known))
                {
                    id = known;
                }

                endpoint.Id = id ?? IdGenerator.NewEndpointId();
                used.Add(endpoint.Id!);
                claimed.Add(endpoint.Id!);
                changed = true;
            }

            return changed;
        }

        #endregion
    }
}
