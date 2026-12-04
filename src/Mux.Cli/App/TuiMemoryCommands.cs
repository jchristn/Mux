namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Localization;

    /// <summary>
    /// The <c>#</c> quick-add and <c>/memory</c> commands of the interactive shell.
    /// </summary>
    internal sealed class TuiMemoryCommands
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiMemoryCommands"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiMemoryCommands(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// "# text" saves a project memory and "#global text" a global one, without a model call. A prompt that
        /// starts with "#" but has nothing after it, or a Markdown heading ("## ..."), is sent as a normal prompt.
        /// </summary>
        internal bool TryQuickRemember(string prompt)
        {
            if (_Context.Memory == null || !Mux.Core.Memory.MemoryQuickAdd.TryParse(prompt, out Mux.Core.Memory.MemoryScopeEnum scope, out string text))
            {
                return false;
            }

            try
            {
                _Shell.WriteNotice(Loc.T("tui.memory.quickAdded", Mux.Core.Memory.MemoryQuickAdd.Save(_Context.Memory, scope, text, _Context.HookWorkingDirectory)));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.memory.saveFailed", ex.Message));
            }

            return true;
        }

        /// <summary>
        /// Handles <c>/memory</c>: lists, adds, edits, or removes memories.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void HandleMemoryArgument(string argument)
        {
            if (_Context.Memory == null)
            {
                _Shell.WriteNotice(Loc.T("tui.memory.disabled"));
                return;
            }

            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string rest = parts.Length > 1 ? parts[1] : string.Empty;
            try
            {
                switch (verb)
                {
                    case "list":
                        WriteMemoryList();
                        return;
                    case "show":
                    case "delete":
                    case "rm":
                    case "edit":
                        if (string.IsNullOrWhiteSpace(rest))
                        {
                            _Shell.WriteNotice(Loc.T("tui.memory.nameRequired", verb));
                            return;
                        }

                        Mux.Core.Memory.MemoryEntry? entry = _Context.Memory.Get(rest, null, _Context.HookWorkingDirectory);
                        if (entry == null)
                        {
                            _Shell.WriteNotice(Loc.T("tui.memory.notFound", rest));
                            return;
                        }

                        if (verb == "show")
                        {
                            _Shell.WriteNotice(Loc.T("tui.memory.showHeader", entry.Slug, TuiPresentation.ScopeLabel(entry.Scope), entry.UpdatedUtc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
                            _Shell.WriteNotice(entry.Description);
                            if (!string.Equals(entry.Content, entry.Description, StringComparison.Ordinal))
                            {
                                _Shell.WriteNotice(entry.Content);
                            }

                            return;
                        }

                        if (verb == "edit")
                        {
                            _ = EditMemoryAsync(entry);
                            return;
                        }

                        _Context.Memory.Delete(entry.Slug, entry.Scope, _Context.HookWorkingDirectory);
                        _Shell.WriteNotice(Loc.T(entry.Scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "tui.memory.deletedGlobal" : "tui.memory.deletedProject", entry.Slug));
                        return;
                    case "clear":
                        bool confirmed = rest.IndexOf("--yes", StringComparison.OrdinalIgnoreCase) >= 0;
                        Mux.Core.Memory.MemoryScopeEnum scope = rest.IndexOf("global", StringComparison.OrdinalIgnoreCase) >= 0
                            ? Mux.Core.Memory.MemoryScopeEnum.Global
                            : Mux.Core.Memory.MemoryScopeEnum.Project;
                        int count = _Context.Memory.List(scope, _Context.HookWorkingDirectory).Count;
                        if (count == 0)
                        {
                            _Shell.WriteNotice(Loc.T(scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "tui.memory.noneToClearGlobal" : "tui.memory.noneToClearProject"));
                            return;
                        }

                        if (!confirmed)
                        {
                            _Shell.WriteNotice(Loc.Plural(scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "tui.memory.confirmClearGlobal" : "tui.memory.confirmClearProject", count));
                            return;
                        }

                        _Shell.WriteNotice(Loc.Plural(scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "tui.memory.clearedGlobal" : "tui.memory.clearedProject", _Context.Memory.Clear(scope, _Context.HookWorkingDirectory)));
                        return;
                    default:
                        _Shell.WriteNotice(Loc.T("tui.memory.usage"));
                        return;
                }
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.memory.error", ex.Message));
            }
        }

        #endregion

        #region Private-Methods

        private void WriteMemoryList()
        {
            List<Mux.Core.Memory.MemoryEntry> entries = _Context.Memory!.ListAll(_Context.HookWorkingDirectory);
            if (entries.Count == 0)
            {
                _Shell.WriteNotice(Loc.T("tui.memory.empty"));
                return;
            }

            _Shell.WriteNotice(Loc.T("tui.memory.listTitle", entries.Count));
            foreach (Mux.Core.Memory.MemoryEntry entry in entries)
            {
                _Shell.WriteNotice("  [" + TuiPresentation.ScopeLabel(entry.Scope) + "] " + entry.Slug + ": " + TuiPresentation.Truncate(entry.Description, 90));
            }

            _Shell.WriteNotice(Loc.T("tui.memory.listFooter"));
        }

        private async Task EditMemoryAsync(Mux.Core.Memory.MemoryEntry entry)
        {
            SkillEditorModal editor = new SkillEditorModal(Loc.T("tui.memory.editorTitle", entry.Slug), entry.Content);
            _Shell.App.Modals.Push(editor);
            object? result = await editor.Completion.ConfigureAwait(false);
            if (!(result is string edited) || string.Equals(edited, entry.Content, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                _Context.Memory!.Save(entry.Slug, entry.Description, edited, entry.Scope, _Context.HookWorkingDirectory, out _);
                _Shell.WriteNotice(Loc.T("tui.memory.saved", entry.Slug));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.memory.saveFailed", ex.Message));
            }
        }

        #endregion
    }
}
