namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// The way to change endpoints. Each operation takes the <c>endpoints.lock</c>, applies one change to the file as
    /// it is now (never to a list read earlier), saves, and returns an <see cref="EndpointChangeSet"/> naming exactly
    /// the endpoints and fields that changed. Endpoints are addressed by id. Names stay unique (compared
    /// case-insensitively). Operations on one endpoint accept an optional <c>ifMatch</c> revision (see
    /// <see cref="EndpointFields.Revision"/>); when given and stale, nothing is written.
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    public sealed class EndpointMutations
    {
        #region Public-Members

        /// <summary>The store the changes are saved through.</summary>
        public EndpointStore Store { get; }

        /// <summary>The origin recorded on every change set from this instance.</summary>
        public EndpointChangeOriginEnum Origin { get; }

        /// <summary>
        /// True when this instance's writes raise no <see cref="EndpointsFileWatcher"/> event in this process, because
        /// the caller reports each change itself from the returned change set (the sync engine). Watchers in other
        /// processes still see every write. Default false.
        /// </summary>
        public bool SuppressFileEvents { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public EndpointMutations(EndpointStore store, EndpointChangeOriginEnum origin)
            : this(store, origin, false)
        {
        }

        /// <summary>
        /// Instantiate, choosing whether writes raise watcher events in this process.
        /// </summary>
        /// <param name="store">The store to save through.</param>
        /// <param name="origin">The origin to record on change sets.</param>
        /// <param name="suppressFileEvents">True when the caller reports each change itself, so this process's
        /// <see cref="EndpointsFileWatcher"/> raises no second event for it (see <see cref="SuppressFileEvents"/>).</param>
        /// <exception cref="ArgumentNullException"><paramref name="store"/> is null.</exception>
        public EndpointMutations(EndpointStore store, EndpointChangeOriginEnum origin, bool suppressFileEvents)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            Origin = origin;
            SuppressFileEvents = suppressFileEvents;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Add an endpoint. A supplied id is kept when free; otherwise one is minted. When it is flagged default, the
        /// others are demoted.
        /// </summary>
        /// <param name="endpoint">The endpoint; copied, not changed.</param>
        /// <returns>The change set; its first id is the new endpoint's.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank.</exception>
        /// <exception cref="EndpointConflictException">The name or id is taken.</exception>
        public EndpointChangeSet Add(EndpointConfig endpoint)
        {
            return Run(EndpointChangeKindEnum.Add, list => AddTo(list, endpoint));
        }

        /// <summary>Add an endpoint (see <see cref="Add"/>).</summary>
        /// <param name="endpoint">The endpoint; copied, not changed.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank.</exception>
        /// <exception cref="EndpointConflictException">The name or id is taken.</exception>
        public Task<EndpointChangeSet> AddAsync(EndpointConfig endpoint, CancellationToken token)
        {
            return RunAsync(EndpointChangeKindEnum.Add, list => AddTo(list, endpoint), token);
        }

        /// <summary>
        /// Change the named fields of one endpoint; every other field keeps its value on disk.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="patch">The fields to change.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null to skip the check.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="patch"/> is null.</exception>
        /// <exception cref="ArgumentException">A field is unknown, is the id, or has a value that does not fit.</exception>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        /// <exception cref="EndpointConflictException">The patch renames it to a name in use.</exception>
        /// <exception cref="EndpointPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public EndpointChangeSet Patch(string id, EndpointPatch patch, string? ifMatch = null)
        {
            return Run(EndpointChangeKindEnum.Patch, list => PatchIn(list, id, patch, ifMatch));
        }

        /// <summary>Change the named fields of one endpoint (see <see cref="Patch"/>).</summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="patch">The fields to change.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="patch"/> is null.</exception>
        /// <exception cref="ArgumentException">A field is unknown, is the id, or has a value that does not fit.</exception>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        /// <exception cref="EndpointConflictException">The patch renames it to a name in use.</exception>
        /// <exception cref="EndpointPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public Task<EndpointChangeSet> PatchAsync(string id, EndpointPatch patch, string? ifMatch, CancellationToken token)
        {
            return RunAsync(EndpointChangeKindEnum.Patch, list => PatchIn(list, id, patch, ifMatch), token);
        }

        /// <summary>
        /// Rename one endpoint; its id, and so its secrets and sync record, are kept.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="newName">The new name.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentException"><paramref name="newName"/> is blank.</exception>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        /// <exception cref="EndpointConflictException">Another endpoint has the name.</exception>
        /// <exception cref="EndpointPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public EndpointChangeSet Rename(string id, string newName, string? ifMatch = null)
        {
            return Run(EndpointChangeKindEnum.Rename, list => PatchIn(list, id, new EndpointPatch().Set("name", RequireName(newName)), ifMatch));
        }

        /// <summary>
        /// Delete one endpoint. When it was the default, the first remaining endpoint becomes the default.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        /// <exception cref="EndpointPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public EndpointChangeSet Delete(string id, string? ifMatch = null)
        {
            return Run(EndpointChangeKindEnum.Delete, list => list.RemoveAt(IndexOf(list, id, ifMatch)));
        }

        /// <summary>Delete one endpoint (see <see cref="Delete"/>).</summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="ifMatch">The revision the caller last saw, or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        /// <exception cref="EndpointPreconditionFailedException"><paramref name="ifMatch"/> is stale.</exception>
        public Task<EndpointChangeSet> DeleteAsync(string id, string? ifMatch, CancellationToken token)
        {
            return RunAsync(EndpointChangeKindEnum.Delete, list => list.RemoveAt(IndexOf(list, id, ifMatch)), token);
        }

        /// <summary>
        /// Copy one endpoint, secrets included, under a new id. The copy is never the default.
        /// </summary>
        /// <param name="id">The endpoint to copy.</param>
        /// <param name="newName">The copy's name, or null for "name copy" (then "name copy 2" and so on).</param>
        /// <returns>The change set; its id is the copy's.</returns>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        /// <exception cref="EndpointConflictException"><paramref name="newName"/> is in use.</exception>
        public EndpointChangeSet Duplicate(string id, string? newName = null)
        {
            return Run(EndpointChangeKindEnum.Duplicate, list => DuplicateIn(list, id, newName));
        }

        /// <summary>
        /// Add several endpoints at once (each gets a new id), for example one per model found on a provider.
        /// </summary>
        /// <param name="endpoints">The endpoints; copied, not changed.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        /// <exception cref="ArgumentException">A name is blank.</exception>
        /// <exception cref="EndpointConflictException">A name is in use or repeated.</exception>
        public EndpointChangeSet Import(IEnumerable<EndpointConfig> endpoints)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            List<EndpointConfig> items = endpoints.Where(e => e != null).ToList();
            return Run(EndpointChangeKindEnum.Import, list =>
            {
                foreach (EndpointConfig item in items)
                {
                    EndpointConfig copy = item.Clone();
                    copy.Id = null;
                    copy.IsDefault = false;
                    AddTo(list, copy);
                }
            });
        }

        /// <summary>
        /// Make one endpoint the default and demote the rest.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <returns>The change set (empty when it already was the default).</returns>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        public EndpointChangeSet SetDefault(string id)
        {
            return Run(EndpointChangeKindEnum.SetDefault, list => PatchIn(list, id, new EndpointPatch().Set("isDefault", true), null));
        }

        /// <summary>
        /// Set the reasoning effort of one endpoint.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="effort">The effort, or null to send none.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        public EndpointChangeSet SetEffort(string id, ReasoningEffortConfig? effort)
        {
            return Run(EndpointChangeKindEnum.SetEffort, list => PatchIn(list, id, new EndpointPatch().Set("reasoningEffort", effort), null));
        }

        /// <summary>
        /// Set whether one endpoint shows the model's thinking.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="showThinking">True to show it.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        public EndpointChangeSet SetThinking(string id, bool showThinking)
        {
            return Run(EndpointChangeKindEnum.SetThinking, list => PatchIn(list, id, new EndpointPatch().Set("showThinking", showThinking), null));
        }

        /// <summary>
        /// Set whether one endpoint is kept on this machine only (never synced).
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="exclude">True to keep it local.</param>
        /// <returns>The change set.</returns>
        /// <exception cref="EndpointNotFoundException">No endpoint has <paramref name="id"/>.</exception>
        public EndpointChangeSet SetExclude(string id, bool exclude)
        {
            return Run(EndpointChangeKindEnum.SetExclude, list => PatchIn(list, id, new EndpointPatch().Set("syncExclude", exclude), null));
        }

        #endregion

        #region Private-Methods

        private EndpointChangeSet Run(EndpointChangeKindEnum kind, Action<List<EndpointConfig>> change)
        {
            List<EndpointConfig> before = new List<EndpointConfig>();
            List<EndpointConfig> after = Store.Update(list =>
            {
                before.AddRange(EndpointStore.Normalize(list, list));
                change(list);
            }, SuppressFileEvents);
            return BuildChangeSet(kind, before, after);
        }

        private async Task<EndpointChangeSet> RunAsync(EndpointChangeKindEnum kind, Action<List<EndpointConfig>> change, CancellationToken token)
        {
            List<EndpointConfig> before = new List<EndpointConfig>();
            List<EndpointConfig> after = await Store.UpdateAsync(list =>
            {
                before.AddRange(EndpointStore.Normalize(list, list));
                change(list);
            }, SuppressFileEvents, token).ConfigureAwait(false);
            return BuildChangeSet(kind, before, after);
        }

        private EndpointChangeSet BuildChangeSet(EndpointChangeKindEnum kind, List<EndpointConfig> before, List<EndpointConfig> after)
        {
            Dictionary<string, EndpointConfig> beforeById = before.Where(e => e.Id != null).GroupBy(e => e.Id!).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            Dictionary<string, EndpointConfig> afterById = after.Where(e => e.Id != null).GroupBy(e => e.Id!).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            EndpointChangeSet changes = new EndpointChangeSet
            {
                Kind = kind,
                Origin = Origin,
                FileEventSuppressed = SuppressFileEvents,
                BeforeHash = EndpointFields.ListHash(before),
                AfterHash = EndpointFields.ListHash(after),
                TimestampUtc = DateTime.UtcNow,
                Endpoints = after
            };

            SortedSet<string> keys = new SortedSet<string>(StringComparer.Ordinal);
            IEnumerable<string> ids = after.Select(e => e.Id!).Concat(before.Select(e => e.Id!).Where(id => !afterById.ContainsKey(id)));
            foreach (string id in ids.Distinct(StringComparer.Ordinal))
            {
                beforeById.TryGetValue(id, out EndpointConfig? previous);
                afterById.TryGetValue(id, out EndpointConfig? current);
                List<string> differences = EndpointFields.Differences(previous, current);
                if (differences.Count == 0) continue;
                changes.EndpointIds.Add(id);
                keys.UnionWith(differences);
            }

            changes.FieldKeys = keys.ToList();
            return changes;
        }

        private static void AddTo(List<EndpointConfig> list, EndpointConfig endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));
            EndpointConfig copy = endpoint.Clone();
            RequireName(copy.Name);
            EnsureNameFree(list, copy.Name, null);
            if (!string.IsNullOrEmpty(copy.Id) && list.Any(e => string.Equals(e.Id, copy.Id, StringComparison.Ordinal)))
            {
                throw new EndpointConflictException(copy.Id!, "An endpoint with id '" + copy.Id + "' already exists.");
            }

            if (copy.IsDefault) Demote(list);
            list.Add(copy);
        }

        private static void PatchIn(List<EndpointConfig> list, string id, EndpointPatch patch, string? ifMatch)
        {
            if (patch == null) throw new ArgumentNullException(nameof(patch));
            int index = IndexOf(list, id, ifMatch);
            EndpointConfig patched = patch.ApplyTo(list[index]);
            RequireName(patched.Name);
            EnsureNameFree(list, patched.Name, id);
            if (patched.IsDefault && !list[index].IsDefault) Demote(list);
            list[index] = patched;
        }

        private static void DuplicateIn(List<EndpointConfig> list, string id, string? newName)
        {
            EndpointConfig source = list[IndexOf(list, id, null)];
            EndpointConfig copy = source.Clone();
            copy.Id = null;
            copy.IsDefault = false;
            if (newName != null)
            {
                copy.Name = RequireName(newName);
            }
            else
            {
                string name = source.Name + " copy";
                for (int n = 2; list.Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)); n++)
                {
                    name = source.Name + " copy " + n;
                }

                copy.Name = name;
            }

            AddTo(list, copy);
        }

        private static int IndexOf(List<EndpointConfig> list, string id, string? ifMatch)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new EndpointNotFoundException(id ?? string.Empty);
            int index = list.FindIndex(e => string.Equals(e.Id, id, StringComparison.Ordinal));
            if (index < 0) throw new EndpointNotFoundException(id);
            if (ifMatch != null)
            {
                string revision = EndpointFields.Revision(list[index]);
                if (!string.Equals(revision, ifMatch.Trim().Trim('"'), StringComparison.Ordinal))
                {
                    throw new EndpointPreconditionFailedException(id, ifMatch, revision);
                }
            }

            return index;
        }

        private static void EnsureNameFree(List<EndpointConfig> list, string name, string? exceptId)
        {
            bool taken = list.Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)
                && (exceptId == null || !string.Equals(e.Id, exceptId, StringComparison.Ordinal)));
            if (taken) throw new EndpointConflictException(name, "An endpoint named '" + name + "' already exists.");
        }

        private static string RequireName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("An endpoint name is required.", nameof(name));
            return name;
        }

        private static void Demote(List<EndpointConfig> list)
        {
            foreach (EndpointConfig endpoint in list) endpoint.IsDefault = false;
        }

        #endregion
    }
}
