namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading.Tasks;
    using Mux.Core.Sessions;
    using Mux.Localization;
    using TUIKit.Content;
    using TUIKit.Modals;

    /// <summary>
    /// The <c>/sessions</c> browser of the interactive shell and its per-session actions.
    /// </summary>
    internal sealed class TuiSessionBrowser
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        // The widest a session title may render in the /sessions browser before it is truncated.
        private const int SessionTitleColumnMax = 72;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiSessionBrowser"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiSessionBrowser(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Opens the session browser.
        /// </summary>
        internal void OpenSessionBrowser()
        {
            if (_Context.Store == null)
            {
                _Shell.App.Modals.Push(new MessageModal(Loc.T("tui.sessions.title"), Loc.T("tui.sessions.persistenceDisabled"), new List<string> { Loc.T("tui.sessions.ok") }));
                return;
            }

            IReadOnlyList<SessionSnapshot> loaded = _Context.Store.ListAsync(_Shell.ShutdownToken).GetAwaiter().GetResult();
            if (loaded.Count == 0)
            {
                _Shell.App.Modals.Push(new MessageModal(Loc.T("tui.sessions.title"), Loc.T("tui.sessions.noSaved"), new List<string> { Loc.T("tui.sessions.ok") }));
                return;
            }

            // Sort newest-updated first (falling back to creation time) so a session just created on any
            // surface appears at the top, matching the Desktop sidebar and Web dashboard ordering. The store
            // enumerates files in arbitrary filesystem order, which otherwise buries a new session mid-list.
            List<SessionSnapshot> sessions = new List<SessionSnapshot>(loaded);
            sessions.Sort((a, b) =>
            {
                int byUpdated = b.UpdatedUtc.CompareTo(a.UpdatedUtc);
                return byUpdated != 0 ? byUpdated : b.CreatedUtc.CompareTo(a.CreatedUtc);
            });

            // Title / last-updated / model / id, each column on one vertical axis. Titles are capped so a single
            // very long one cannot push the other columns off-screen; the modal sizes to the widest row.
            List<IReadOnlyList<string>> rows = new List<IReadOnlyList<string>>();
            foreach (SessionSnapshot session in sessions)
            {
                string title = string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title;
                DateTime updated = session.UpdatedUtc == default ? session.CreatedUtc : session.UpdatedUtc;
                rows.Add(new[]
                {
                    TuiPresentation.Truncate(title.Replace('\n', ' ').Trim(), SessionTitleColumnMax),
                    updated == default ? string.Empty : updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                    session.Model ?? string.Empty,
                    session.Id,
                });
            }

            IReadOnlyList<string> labels = ColumnFormatter.Format(rows, 3);
            WideSelectModal modal = WideSelectModal.Fit(Loc.T("tui.sessions.browserTitle"), labels);
            _Shell.App.Modals.Push(modal);
            _ = ResolveSessionBrowserAsync(modal, sessions);
        }

        #endregion

        #region Private-Methods

        private async Task ResolveSessionBrowserAsync(WideSelectModal modal, IReadOnlyList<SessionSnapshot> sessions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= sessions.Count)
            {
                return;
            }

            await ShowSessionActionsAsync(sessions[index]).ConfigureAwait(false);
        }

        // The action menu shown after picking a session in the browser. Backed by the shared
        // Mux.Core.Sessions.SessionManager so the TUI offers the same verbs (resume/rename/duplicate/
        // export/delete) as the Desktop and Web surfaces over the one on-disk session store.
        private async Task ShowSessionActionsAsync(SessionSnapshot session)
        {
            if (_Context.Store == null)
            {
                return;
            }

            string label = string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title;
            List<string> actions = new List<string>
            {
                Loc.T("tui.sessions.actionResume"),
                Loc.T("tui.sessions.actionRename"),
                Loc.T("tui.sessions.actionDuplicate"),
                Loc.T("tui.sessions.actionExportMarkdown"),
                Loc.T("tui.sessions.actionExportHtml"),
                Loc.T("tui.sessions.actionDelete"),
                Loc.T("tui.sessions.actionEditLabels"),
                Loc.T("tui.sessions.actionEditTags"),
            };
            WideSelectModal actionModal = WideSelectModal.Fit(Loc.T("tui.sessions.actionsTitle", label), actions);
            _Shell.App.Modals.Push(actionModal);
            object? actionResult = await actionModal.Completion.ConfigureAwait(false);
            if (!(actionResult is int action) || action < 0)
            {
                return;
            }

            SessionManager manager = new SessionManager(_Context.Store);
            switch (action)
            {
                case 0:
                    _Controllers.Session.RestoreSession(SessionResumeService.Resume(session));
                    // The displayed conversation is now this session, point live cross-surface sync at it so a
                    // turn added elsewhere reloads here (the read-only JobManager.SessionId cannot change).
                    _Context.ActiveSessionId = session.Id;
                    _Controllers.Session.StartSessionMirror(session.Id);
                    break;
                case 1:
                    await RenameSessionAsync(manager, session).ConfigureAwait(false);
                    break;
                case 2:
                    SessionInfo? copy = await manager.DuplicateAsync(session.Id, _Shell.ShutdownToken).ConfigureAwait(false);
                    _Shell.WriteNotice(copy == null ? Loc.T("tui.sessions.duplicateFailed") : Loc.T("tui.sessions.duplicated", copy.Title));
                    break;
                case 3:
                    await ExportSessionAsync(manager, session, "md").ConfigureAwait(false);
                    break;
                case 4:
                    await ExportSessionAsync(manager, session, "html").ConfigureAwait(false);
                    break;
                case 5:
                    await DeleteSessionAsync(manager, session, label).ConfigureAwait(false);
                    break;
                case 6:
                    await EditSessionLabelsAsync(manager, session).ConfigureAwait(false);
                    break;
                case 7:
                    await EditSessionTagsAsync(manager, session).ConfigureAwait(false);
                    break;
            }
        }

        // Browsed-session label editor: prompts for a comma-separated label set and replaces the session's
        // labels with it (adds the new ones, removes any dropped), so a non-active session can be managed too.
        private async Task EditSessionLabelsAsync(SessionManager manager, SessionSnapshot session)
        {
            SessionSnapshot? current = await _Context.Store!.LoadAsync(session.Id, _Shell.ShutdownToken).ConfigureAwait(false);
            string existing = current == null ? string.Empty : string.Join(", ", current.Labels);
            PromptModal prompt = new PromptModal(Loc.T("tui.sessions.labelsPrompt"), existing);
            _Shell.App.Modals.Push(prompt);
            object? entered = await prompt.Completion.ConfigureAwait(false);
            if (!(entered is string text))
            {
                return;
            }

            List<string> desired = new List<string>();
            foreach (string part in text.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryNormalizeLabel(part, out string normalized, out _)
                    && !desired.Exists(l => string.Equals(l, normalized, StringComparison.OrdinalIgnoreCase)))
                {
                    desired.Add(normalized);
                }
            }

            // Remove labels no longer desired, then add the rest.
            if (current != null)
            {
                foreach (string label in new List<string>(current.Labels))
                {
                    if (!desired.Exists(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)))
                    {
                        await manager.RemoveLabelAsync(session.Id, label, _Shell.ShutdownToken).ConfigureAwait(false);
                    }
                }
            }

            foreach (string label in desired)
            {
                await manager.AddLabelAsync(session.Id, label, _Shell.ShutdownToken).ConfigureAwait(false);
            }

            _Shell.WriteNotice(Loc.T("tui.sessions.labelsUpdated", desired.Count == 0 ? Loc.T("tui.sessions.none") : string.Join(", ", desired)));
        }

        // Browsed-session tag editor: prompts for a comma-separated key:value set and replaces the session's
        // tags with it.
        private async Task EditSessionTagsAsync(SessionManager manager, SessionSnapshot session)
        {
            SessionSnapshot? current = await _Context.Store!.LoadAsync(session.Id, _Shell.ShutdownToken).ConfigureAwait(false);
            string existing = current == null ? string.Empty : string.Join(", ", current.Tags.ConvertAll(t => t.Key + ": " + t.Value));
            PromptModal prompt = new PromptModal(Loc.T("tui.sessions.tagsPrompt"), existing);
            _Shell.App.Modals.Push(prompt);
            object? entered = await prompt.Completion.ConfigureAwait(false);
            if (!(entered is string text))
            {
                return;
            }

            List<Mux.Core.Sessions.SessionTag> desired = new List<Mux.Core.Sessions.SessionTag>();
            foreach (string part in text.Split(','))
            {
                if (Mux.Core.Sessions.SessionMetadataNormalizer.TryParseTag(part, out Mux.Core.Sessions.SessionTag? tag, out _) && tag != null
                    && !desired.Exists(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    desired.Add(tag);
                }
            }

            if (current != null)
            {
                foreach (Mux.Core.Sessions.SessionTag tag in new List<Mux.Core.Sessions.SessionTag>(current.Tags))
                {
                    if (!desired.Exists(t => string.Equals(t.Key, tag.Key, StringComparison.OrdinalIgnoreCase)))
                    {
                        await manager.RemoveTagAsync(session.Id, tag.Key, _Shell.ShutdownToken).ConfigureAwait(false);
                    }
                }
            }

            foreach (Mux.Core.Sessions.SessionTag tag in desired)
            {
                await manager.SetTagAsync(session.Id, tag.Key, tag.Value, _Shell.ShutdownToken).ConfigureAwait(false);
            }

            _Shell.WriteNotice(Loc.T("tui.sessions.tagsUpdated", desired.Count == 0 ? Loc.T("tui.sessions.none") : string.Join(", ", desired.ConvertAll(t => t.Key + ": " + t.Value))));
        }

        private async Task RenameSessionAsync(SessionManager manager, SessionSnapshot session)
        {
            PromptModal prompt = new PromptModal(Loc.T("tui.sessions.renamePrompt"), string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title);
            _Shell.App.Modals.Push(prompt);
            object? entered = await prompt.Completion.ConfigureAwait(false);
            string title = (entered as string ?? string.Empty).Trim();
            if (title.Length == 0)
            {
                return;
            }

            SessionInfo? updated = await manager.RenameAsync(session.Id, title, _Shell.ShutdownToken).ConfigureAwait(false);
            if (updated != null && string.Equals(session.Id, _Controllers.SessionMetadata.ActiveSessionId(), StringComparison.Ordinal))
            {
                _Shell.App.SetTerminalTitle(updated.Title);
            }

            _Shell.WriteNotice(updated == null ? Loc.T("tui.sessions.renameFailed") : Loc.T("tui.sessions.renamed", updated.Title));
        }

        private async Task ExportSessionAsync(SessionManager manager, SessionSnapshot session, string format)
        {
            string? rendered = await manager.ExportAsync(session.Id, format, _Shell.ShutdownToken).ConfigureAwait(false);
            if (rendered == null)
            {
                _Shell.WriteNotice(Loc.T("tui.sessions.exportFailed"));
                return;
            }

            string ext = string.Equals(format, "html", StringComparison.OrdinalIgnoreCase) ? "html" : "md";
            string baseName = TuiPresentation.SanitizeFileStem(string.IsNullOrWhiteSpace(session.Title) ? session.Id : session.Title);
            if (string.IsNullOrEmpty(baseName))
            {
                baseName = session.Id;
            }

            string path = Path.Combine(_Context.HookWorkingDirectory, baseName + "." + ext);
            try
            {
                await File.WriteAllTextAsync(path, rendered, _Shell.ShutdownToken).ConfigureAwait(false);
                _Shell.WriteNotice(Loc.T("tui.sessions.exported", path));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.sessions.exportWriteFailed", ex.Message));
            }
        }

        private async Task DeleteSessionAsync(SessionManager manager, SessionSnapshot session, string label)
        {
            MessageModal confirm = new MessageModal(Loc.T("tui.sessions.deleteTitle"), Loc.T("tui.sessions.deleteConfirm", label), new List<string> { Loc.T("tui.sessions.actionDelete"), Loc.T("tui.sessions.cancel") });
            _Shell.App.Modals.Push(confirm);
            object? confirmResult = await confirm.Completion.ConfigureAwait(false);
            if (!(confirmResult is int c) || c != 0)
            {
                return;
            }

            bool deleted = await manager.DeleteAsync(session.Id, _Shell.ShutdownToken).ConfigureAwait(false);
            _Shell.WriteNotice(deleted ? Loc.T("tui.sessions.deleted", label) : Loc.T("tui.sessions.deleteFailed"));
        }

        #endregion
    }
}
