namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading.Tasks;
    using Mux.Core.Sessions;
    using Mux.Localization;
    using TUIKit.Modals;

    /// <summary>
    /// Working directory, labels, tags, and session naming commands of the interactive shell.
    /// </summary>
    internal sealed class TuiSessionMetadataCommands
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiSessionMetadataCommands"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiSessionMetadataCommands(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Command handler (menu / keybinding / bare "/cwd"): report the current working directory.
        /// </summary>
        internal void ShowWorkingDirectory()
        {
            _Shell.WriteNotice(Loc.T("tui.metadata.workingDirectory", _Context.HookWorkingDirectory));
        }

        /// <summary>
        /// Slash-argument handler ("/cwd &lt;path&gt;"): change the working directory for subsequent turns, or
        /// report the current directory when called with no path.
        /// </summary>
        internal void ChangeWorkingDirectory(string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                ShowWorkingDirectory();
                return;
            }

            Mux.Core.Utility.WorkingDirectoryResolution resolution =
                Mux.Core.Utility.WorkingDirectoryResolver.Resolve(_Context.HookWorkingDirectory, argument);
            if (!resolution.Ok)
            {
                _Shell.WriteNotice(Loc.T("tui.presentation.warning", resolution.Error));
                return;
            }

            ApplyWorkingDirectory(resolution.Path);
        }

        /// <summary>
        /// Command handlers for /label and /tag. The no-argument form lists current metadata; the argument
        /// form adds/sets or (with an "rm"/"remove"/"-" prefix) removes. All work runs off the shared
        /// SessionManager so normalization and dedupe match every other surface.
        /// </summary>
        internal void ShowSessionLabels()
        {
            _ = ShowSessionLabelsAsync();
        }

        /// <summary>
        /// Shows the active session's tags.
        /// </summary>
        internal void ShowSessionTags()
        {
            _ = ShowSessionTagsAsync();
        }

        /// <summary>
        /// Handles <c>/label</c> with an argument.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void HandleLabelArgument(string argument)
        {
            _ = HandleLabelAsync(argument ?? string.Empty);
        }

        /// <summary>
        /// Handles <c>/tag</c> with an argument.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void HandleTagArgument(string argument)
        {
            _ = HandleTagAsync(argument ?? string.Empty);
        }

        /// <summary>
        /// Returns the id of the session shown in the transcript.
        /// </summary>
        /// <returns>The session id.</returns>
        internal string ActiveSessionId()
        {
            return string.IsNullOrEmpty(_Context.ActiveSessionId) ? _Context.JobManager.SessionId : _Context.ActiveSessionId;
        }

        /// <summary>
        /// Slash-argument handler for /rename (alias /title): names the active session and shows that name in the
        /// terminal tab. "/rename &lt;name&gt;" sets it, a bare "/rename" asks for it (filled in with the current name),
        /// and "/rename --reset" drops the name and gives the tab its original title back. The name is pinned in
        /// the session store, so other surfaces show it and automatic titling leaves it alone.
        /// </summary>
        internal void HandleRenameArgument(string argument)
        {
            _ = HandleRenameAsync(argument ?? string.Empty);
        }

        /// <summary>
        /// Shows a session's name in the terminal tab when the user pinned one, and the terminal's own title when not.
        /// </summary>
        internal void ApplySessionTitleToTerminal(string title, bool pinned)
        {
            string? desired = pinned && !string.IsNullOrWhiteSpace(title) ? title : null;
            if (!string.Equals(_Shell.App.TerminalTitle, desired, StringComparison.Ordinal))
            {
                _Shell.App.SetTerminalTitle(desired);
            }
        }

        /// <summary>
        /// Follows a session name pinned on another surface into the terminal title.
        /// </summary>
        /// <param name="sessionId">The session id.</param>
        /// <returns>A task that completes when the title is applied.</returns>
        internal async Task SyncTerminalTitleFromStoreAsync(string sessionId)
        {
            if (_Context.Store == null)
            {
                return;
            }

            SessionSnapshot? snapshot;
            try
            {
                snapshot = await _Context.Store.LoadAsync(sessionId, _Shell.ShutdownToken).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A file mid-replace or a shutdown: the next change event brings the title in line.
                return;
            }

            if (snapshot != null && string.Equals(sessionId, ActiveSessionId(), StringComparison.Ordinal))
            {
                ApplySessionTitleToTerminal(snapshot.Title, snapshot.TitlePinned);
            }
        }

        #endregion

        #region Private-Methods

        private void ApplyWorkingDirectory(string directory)
        {
            _Context.HookWorkingDirectory = directory;

            // Re-probe git so /undo and /redo target the new directory's repository (or disable them when it
            // is not a work tree). The checkpoint history from the previous directory is intentionally dropped.
            try
            {
                Mux.Core.Checkpoints.GitCheckpointService service = new Mux.Core.Checkpoints.GitCheckpointService(directory);
                _Context.CheckpointManager = service.IsRepositoryAsync(_Shell.ShutdownToken).GetAwaiter().GetResult()
                    ? new Mux.Core.Checkpoints.CheckpointManager(service)
                    : null;
            }
            catch (Exception)
            {
                _Context.CheckpointManager = null;
            }

            // Update the per-turn agent options: the working directory tools resolve against and the
            // re-substituted {WorkingDirectory} in the system prompt, so the next turn uses the new directory.
            _Context.OnWorkingDirectoryChanged?.Invoke(directory);

            _Shell.WriteNotice(Loc.T("tui.metadata.workingDirectoryChanged", directory));
        }

        // Ensure the active session has a file on disk before a metadata mutation loads it (a brand-new
        // session may not have been saved yet). Persisting preserves any labels/tags already stored.
        private async Task EnsureSessionPersistedAsync()
        {
            if (_Context.Store == null) return;
            string id = ActiveSessionId();
            SessionSnapshot? existing = await _Context.Store.LoadAsync(id, _Shell.ShutdownToken).ConfigureAwait(false);
            if (existing == null)
            {
                SessionSnapshot snapshot = _Controllers.Session.BuildSnapshot();
                await new SessionService(_Context.Store).PersistConversationAsync(snapshot, _Shell.ShutdownToken).ConfigureAwait(false);
            }
        }

        private async Task ShowSessionLabelsAsync()
        {
            if (_Context.Store == null) { _Shell.WriteNotice(Loc.T("tui.sessions.persistenceDisabled")); return; }

            SessionSnapshot? snapshot = await _Context.Store.LoadAsync(ActiveSessionId(), _Shell.ShutdownToken).ConfigureAwait(false);
            List<string> labels = snapshot?.Labels ?? new List<string>();
            _Shell.WriteNotice(TuiPresentation.DescribeLabels(labels));
        }

        private async Task ShowSessionTagsAsync()
        {
            if (_Context.Store == null) { _Shell.WriteNotice(Loc.T("tui.sessions.persistenceDisabled")); return; }

            SessionSnapshot? snapshot = await _Context.Store.LoadAsync(ActiveSessionId(), _Shell.ShutdownToken).ConfigureAwait(false);
            List<Mux.Core.Sessions.SessionTag> tags = snapshot?.Tags ?? new List<Mux.Core.Sessions.SessionTag>();
            _Shell.WriteNotice(TuiPresentation.DescribeTags(tags));
        }

        private async Task HandleLabelAsync(string argument)
        {
            if (_Context.Store == null) { _Shell.WriteNotice(Loc.T("tui.sessions.persistenceDisabled")); return; }

            argument = argument.Trim();
            if (argument.Length == 0) { await ShowSessionLabelsAsync().ConfigureAwait(false); return; }

            try
            {
                await EnsureSessionPersistedAsync().ConfigureAwait(false);
                Mux.Core.Sessions.SessionManager manager = new Mux.Core.Sessions.SessionManager(_Context.Store);
                string id = ActiveSessionId();

                if (TuiPresentation.TryStripRemovePrefix(argument, out string toRemove))
                {
                    Mux.Core.Sessions.SessionInfo? info = await manager.RemoveLabelAsync(id, toRemove, _Shell.ShutdownToken).ConfigureAwait(false);
                    _Shell.WriteNotice(info == null ? Loc.T("tui.metadata.noActiveSession") : Loc.T("tui.metadata.removedLabel", TuiPresentation.DescribeLabels(info)));
                }
                else
                {
                    Mux.Core.Sessions.SessionInfo? info = await manager.AddLabelAsync(id, argument, _Shell.ShutdownToken).ConfigureAwait(false);
                    _Shell.WriteNotice(info == null ? Loc.T("tui.metadata.noActiveSession") : Loc.T("tui.metadata.labeled", TuiPresentation.DescribeLabels(info)));
                }
            }
            catch (ArgumentException ex)
            {
                _Shell.WriteNotice(Loc.T("tui.metadata.warning", ex.Message.TrimEnd('.')));
            }
        }

        private async Task HandleTagAsync(string argument)
        {
            if (_Context.Store == null) { _Shell.WriteNotice(Loc.T("tui.sessions.persistenceDisabled")); return; }

            argument = argument.Trim();
            if (argument.Length == 0) { await ShowSessionTagsAsync().ConfigureAwait(false); return; }

            try
            {
                await EnsureSessionPersistedAsync().ConfigureAwait(false);
                Mux.Core.Sessions.SessionManager manager = new Mux.Core.Sessions.SessionManager(_Context.Store);
                string id = ActiveSessionId();

                if (TuiPresentation.TryStripRemovePrefix(argument, out string keyToRemove))
                {
                    Mux.Core.Sessions.SessionInfo? info = await manager.RemoveTagAsync(id, keyToRemove, _Shell.ShutdownToken).ConfigureAwait(false);
                    _Shell.WriteNotice(info == null ? Loc.T("tui.metadata.noActiveSession") : Loc.T("tui.metadata.removedTag", TuiPresentation.DescribeTags(info)));
                    return;
                }

                int colon = argument.IndexOf(':');
                if (colon < 0)
                {
                    _Shell.WriteNotice(Loc.T("tui.metadata.tagUsage"));
                    return;
                }

                string key = argument.Substring(0, colon);
                string value = argument.Substring(colon + 1);
                Mux.Core.Sessions.SessionInfo? tagged = await manager.SetTagAsync(id, key, value, _Shell.ShutdownToken).ConfigureAwait(false);
                _Shell.WriteNotice(tagged == null ? Loc.T("tui.metadata.noActiveSession") : Loc.T("tui.metadata.tagged", TuiPresentation.DescribeTags(tagged)));
            }
            catch (ArgumentException ex)
            {
                _Shell.WriteNotice(Loc.T("tui.metadata.warning", ex.Message.TrimEnd('.')));
            }
        }

        private async Task HandleRenameAsync(string argument)
        {
            try
            {
                string title = argument.Trim();
                if (string.Equals(title, "--reset", StringComparison.OrdinalIgnoreCase))
                {
                    await ResetSessionNameAsync().ConfigureAwait(false);
                    return;
                }

                if (title.Length == 0)
                {
                    PromptModal prompt = new PromptModal(Loc.T("tui.sessions.renamePrompt"), await CurrentSessionNameAsync().ConfigureAwait(false));
                    _Shell.App.Modals.Push(prompt);
                    object? entered = await prompt.Completion.ConfigureAwait(false);
                    title = (entered as string ?? string.Empty).Trim();
                    if (title.Length == 0)
                    {
                        return;
                    }
                }

                if (_Context.Store == null)
                {
                    _Shell.App.SetTerminalTitle(title);
                    _Shell.WriteNotice(Loc.T("tui.metadata.terminalTitleSet", _Shell.App.TerminalTitle));
                    return;
                }

                await EnsureSessionPersistedAsync().ConfigureAwait(false);
                SessionInfo? updated = await new SessionManager(_Context.Store).RenameAsync(ActiveSessionId(), title, _Shell.ShutdownToken).ConfigureAwait(false);
                if (updated == null)
                {
                    _Shell.WriteNotice(Loc.T("tui.metadata.renameNotLoaded"));
                    return;
                }

                _Shell.App.SetTerminalTitle(updated.Title);
                _Shell.WriteNotice(Loc.T("tui.metadata.renamed", updated.Title));
            }
            catch (OperationCanceledException)
            {
                // Shutting down.
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _Shell.WriteNotice(Loc.T("tui.metadata.renameFailed", ex.Message.TrimEnd('.')));
            }
        }

        // The name the bare /rename prompt starts from: the tab title if Mux set one, else the session's pinned name.
        // An automatic title is not offered, since it is not a name the user chose.
        private async Task<string> CurrentSessionNameAsync()
        {
            string? shown = _Shell.App.TerminalTitle;
            if (!string.IsNullOrEmpty(shown) || _Context.Store == null)
            {
                return shown ?? string.Empty;
            }

            SessionSnapshot? snapshot = await _Context.Store.LoadAsync(ActiveSessionId(), _Shell.ShutdownToken).ConfigureAwait(false);
            return snapshot != null && snapshot.TitlePinned ? snapshot.Title : string.Empty;
        }

        private async Task ResetSessionNameAsync()
        {
            if (_Context.Store != null)
            {
                await new SessionManager(_Context.Store).SetTitlePinnedAsync(ActiveSessionId(), false, _Shell.ShutdownToken).ConfigureAwait(false);
            }

            _Shell.App.SetTerminalTitle(null);
            _Shell.WriteNotice(Loc.T("tui.metadata.nameCleared"));
        }

        #endregion
    }
}
