namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Endpoints;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// The stored endpoint the interactive shell's session runs on, kept so a change to <c>endpoints.json</c> made
    /// elsewhere (another surface, another process, a hand edit) can be told from one this shell made, and applied.
    /// The session follows its endpoint by id, so a rename elsewhere keeps it on the same endpoint.
    /// </summary>
    internal sealed class TuiActiveEndpoint
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private EndpointConfig? _Applied;
        private bool _MissingNotified;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiActiveEndpoint"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiActiveEndpoint(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Records the stored version of the endpoint the session now runs on, so <see cref="Reload"/>
        /// can tell a change made elsewhere from one this shell made.
        /// </summary>
        /// <param name="endpoint">The endpoint as stored.</param>
        internal void NoteApplied(EndpointConfig endpoint)
        {
            lock (_Shell.Sync)
            {
                _Applied = endpoint.Clone();
                _MissingNotified = false;
                if (!string.IsNullOrEmpty(endpoint.Id)) _Context.EndpointId = endpoint.Id;
            }
        }

        /// <summary>
        /// Takes the active endpoint as stored now as the version the session runs on, before watching for changes.
        /// </summary>
        internal void BeginWatching()
        {
            EndpointConfig? active = _Controllers.ModelSettings.LoadActiveEndpoint();
            if (active != null) NoteApplied(active);
        }

        /// <summary>
        /// Follows a change to <c>endpoints.json</c> made anywhere (another surface, another process, a hand edit):
        /// when the active endpoint's stored fields changed, the session switches to the stored version (the next turn
        /// uses it) and the footer and sidebar are refreshed. A rename keeps the session on the same endpoint by id. A
        /// file that does not parse changes nothing. Call on the UI thread.
        /// </summary>
        internal void Reload()
        {
            List<EndpointConfig> endpoints;
            try
            {
                endpoints = SettingsLoader.LoadEndpoints();
            }
            catch (Exception)
            {
                return;
            }

            string name;
            string? id;
            EndpointConfig? applied;
            lock (_Shell.Sync)
            {
                name = _Context.EndpointName;
                id = _Context.EndpointId;
                applied = _Applied;
            }

            EndpointConfig? stored = (string.IsNullOrEmpty(id) ? null : endpoints.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal)))
                ?? endpoints.Find(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            if (stored == null)
            {
                bool notify;
                lock (_Shell.Sync)
                {
                    notify = !_MissingNotified && name.Length > 0;
                    _MissingNotified = true;
                }

                if (notify) _Shell.WriteNotice(Loc.T("tui.endpoints.removedElsewhere", name));
                return;
            }

            if (applied != null && EndpointFields.Differences(applied, stored).Count == 0) return;
            NoteApplied(stored);
            _Context.OnEndpointSelected?.Invoke(stored);
            lock (_Shell.Sync)
            {
                _Context.EndpointName = stored.Name;
                _Context.Model = stored.Model;
                _Context.EffortLabel = TuiPresentation.EffortLabelFor(stored);
                _Context.ThinkingLabel = stored.ShowThinking ? Loc.T("tui.model.thinkingOn") : Loc.T("tui.model.thinkingOff");
            }

            _Shell.WriteNotice(Loc.T("tui.endpoints.changedElsewhere", stored.Name));
            _Controllers.Completion.RefreshFooter();
            _Shell.RefreshSidebar();
        }

        /// <summary>
        /// Records that this shell removed an endpoint, so when it was the active one the file watcher's report of
        /// the removal is not shown as news.
        /// </summary>
        /// <param name="endpoint">The removed endpoint.</param>
        internal void NoteRemoved(EndpointConfig endpoint)
        {
            lock (_Shell.Sync)
            {
                if (string.Equals(endpoint.Id, _Context.EndpointId, StringComparison.Ordinal)) _MissingNotified = true;
            }
        }

        #endregion
    }
}
