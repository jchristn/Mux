namespace Mux.Desktop.Services
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// Turns the desktop's endpoint actions (the Endpoints window, the setup wizard, the effort picker) into single
    /// <see cref="EndpointMutations"/> calls, so each action changes only the endpoint it names in the file as it is now.
    /// A window that read the list earlier can never write that stale list back over endpoints another surface added,
    /// renamed, or deleted in the meantime. Every method returns the endpoints as saved, for the caller to redisplay.
    /// <para>Thread safety: safe to use concurrently; every call is one locked load-modify-save.</para>
    /// </summary>
    public sealed class DesktopEndpointEditor
    {
        #region Public-Members

        /// <summary>The mutations service the editor writes through (origin <c>local</c>).</summary>
        public EndpointMutations Mutations { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over the endpoints in a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory, for example from <c>SettingsLoader.GetConfigDirectory()</c>.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public DesktopEndpointEditor(string configDirectory)
        {
            Mutations = new EndpointMutations(new EndpointStore(configDirectory), EndpointChangeOriginEnum.Local);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Add a new endpoint (from the add form, a duplicate, or the setup wizard). When it is flagged default the
        /// others are demoted; when the file had no endpoints it becomes the default.
        /// </summary>
        /// <param name="endpoint">The endpoint as the form saved it; copied, not changed. A supplied id is kept when free.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> is null.</exception>
        /// <exception cref="ArgumentException">The name is blank.</exception>
        /// <exception cref="EndpointConflictException">The name is in use.</exception>
        public List<EndpointConfig> Add(EndpointConfig endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));
            return Mutations.Add(endpoint).Endpoints;
        }

        /// <summary>
        /// Save an edit made in a form: only the fields that differ between <paramref name="before"/> and
        /// <paramref name="after"/> are written, so a field changed elsewhere since the form opened keeps its new value.
        /// </summary>
        /// <param name="before">A copy of the endpoint taken when the form opened; its id names the endpoint.</param>
        /// <param name="after">The endpoint as the form saved it.</param>
        /// <returns>The endpoints as saved (unchanged when the form changed nothing).</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="EndpointNotFoundException">The endpoint was deleted elsewhere, or has no id.</exception>
        /// <exception cref="EndpointConflictException">The edit renames it to a name in use.</exception>
        public List<EndpointConfig> Edit(EndpointConfig before, EndpointConfig after)
        {
            if (before == null) throw new ArgumentNullException(nameof(before));
            if (after == null) throw new ArgumentNullException(nameof(after));
            EndpointPatch patch = EndpointPatch.FromDifference(before, after);
            if (patch.Count == 0) return Mutations.Store.Load();
            return Mutations.Patch(before.Id ?? string.Empty, patch).Endpoints;
        }

        /// <summary>
        /// Add the endpoints created by an import (one per model found on a provider). Each gets a new id and none
        /// becomes the default.
        /// </summary>
        /// <param name="endpoints">The endpoints to add; copied, not changed.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        /// <exception cref="EndpointConflictException">A name is in use or repeated.</exception>
        public List<EndpointConfig> Import(IEnumerable<EndpointConfig> endpoints)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            return Mutations.Import(endpoints).Endpoints;
        }

        /// <summary>
        /// Delete one endpoint. Deleting one that is already gone is not an error.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <returns>The endpoints as saved.</returns>
        public List<EndpointConfig> Delete(string? id)
        {
            try
            {
                return Mutations.Delete(id ?? string.Empty).Endpoints;
            }
            catch (EndpointNotFoundException)
            {
                return Mutations.Store.Load();
            }
        }

        /// <summary>
        /// Make one endpoint the default and demote the rest.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="EndpointNotFoundException">The endpoint was deleted elsewhere, or has no id.</exception>
        public List<EndpointConfig> SetDefault(string? id)
        {
            return Mutations.SetDefault(id ?? string.Empty).Endpoints;
        }

        /// <summary>
        /// Set the reasoning effort of one endpoint, leaving every other field as stored.
        /// </summary>
        /// <param name="id">The endpoint id.</param>
        /// <param name="effort">The effort, or null to send none.</param>
        /// <returns>The endpoints as saved.</returns>
        /// <exception cref="EndpointNotFoundException">The endpoint was deleted elsewhere, or has no id.</exception>
        public List<EndpointConfig> SetEffort(string? id, ReasoningEffortConfig? effort)
        {
            return Mutations.SetEffort(id ?? string.Empty, effort).Endpoints;
        }

        #endregion
    }
}
