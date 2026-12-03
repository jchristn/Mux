namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Helpers;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Loads, normalizes, and saves <c>endpoints.json</c>. A save copies every endpoint with
    /// <see cref="EndpointConfig.Clone"/>, so no field is dropped; fills in headers and quirks; keeps exactly one
    /// default; mints an <c>ep_</c> id for an endpoint without one (reusing the id its name already has on disk); and
    /// re-mints the later of two equal ids. A save is refused while the file on disk does not parse, so a caller that
    /// turned the parse error into an empty list can never wipe the user's endpoints.
    /// <para>Thread safety: see <see cref="ConfigStore"/>.</para>
    /// </summary>
    public sealed class EndpointStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "endpoints.json";

        /// <summary>The full path of the endpoints file.</summary>
        public string FilePath => PathOf(FileName);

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
        /// Load the endpoints as stored, without normalizing them.
        /// </summary>
        /// <returns>The endpoints; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        public List<EndpointConfig> Load()
        {
            if (!File.Exists(FilePath)) return new List<EndpointConfig>();
            return Parse(AtomicFile.ReadAllTextShared(FilePath));
        }

        /// <summary>
        /// Load the endpoints as stored, without normalizing them.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoints; empty when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<EndpointConfig>> LoadAsync(CancellationToken token)
        {
            if (!File.Exists(FilePath)) return new List<EndpointConfig>();
            return Parse(await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false));
        }

        /// <summary>
        /// Replace the stored endpoints with <paramref name="endpoints"/>, normalized. The list passed in is not changed.
        /// </summary>
        /// <param name="endpoints">The endpoints to persist; null entries are skipped.</param>
        /// <returns>The endpoints as saved, with their ids.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public List<EndpointConfig> Save(List<EndpointConfig> endpoints)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            List<EndpointConfig> current = Load();
            EnsureSeeded();
            List<EndpointConfig> normalized = Normalize(endpoints, current);
            ConfigJson.WriteFile(FilePath, new EndpointsFile { Endpoints = normalized });
            return normalized;
        }

        /// <summary>
        /// Replace the stored endpoints (see <see cref="Save"/>).
        /// </summary>
        /// <param name="endpoints">The endpoints to persist; null entries are skipped.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoints as saved, with their ids.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<EndpointConfig>> SaveAsync(List<EndpointConfig> endpoints, CancellationToken token)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            List<EndpointConfig> current = await LoadAsync(token).ConfigureAwait(false);
            EnsureSeeded();
            List<EndpointConfig> normalized = Normalize(endpoints, current);
            await ConfigJson.WriteFileAsync(FilePath, new EndpointsFile { Endpoints = normalized }, token).ConfigureAwait(false);
            return normalized;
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
            HashSet<string> usedIds = new HashSet<string>(StringComparer.Ordinal);
            bool defaultAssigned = false;
            foreach (EndpointConfig endpoint in endpoints)
            {
                if (endpoint == null) continue;

                EndpointConfig copy = endpoint.Clone();
                copy.Headers ??= new Dictionary<string, string>();
                copy.Quirks ??= Defaults.QuirksForAdapter(copy.AdapterType);
                if (string.IsNullOrEmpty(copy.Id) && idsByName.TryGetValue(copy.Name, out string? knownId) && !usedIds.Contains(knownId))
                {
                    copy.Id = knownId;
                }

                if (string.IsNullOrEmpty(copy.Id) || usedIds.Contains(copy.Id!))
                {
                    copy.Id = IdGenerator.NewEndpointId();
                }

                usedIds.Add(copy.Id!);
                if (copy.IsDefault)
                {
                    if (defaultAssigned) copy.IsDefault = false;
                    defaultAssigned = true;
                }

                normalized.Add(copy);
            }

            if (normalized.Count > 0 && !defaultAssigned)
            {
                normalized[0].IsDefault = true;
            }

            return normalized;
        }

        #endregion

        #region Private-Methods

        private List<EndpointConfig> Parse(string json)
        {
            // Tolerate an empty read: even with atomic writes, a reader can momentarily observe a just-created file as
            // empty, and an empty file simply means "no endpoints yet".
            if (string.IsNullOrWhiteSpace(json)) return new List<EndpointConfig>();
            try
            {
                return ConfigJson.Deserialize<EndpointsFile>(json)?.Endpoints ?? new List<EndpointConfig>();
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(FilePath, ex);
            }
        }

        #endregion
    }
}
