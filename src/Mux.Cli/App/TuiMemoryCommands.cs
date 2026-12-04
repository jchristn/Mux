namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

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
                _Shell.WriteNotice("🧠 " + Mux.Core.Memory.MemoryQuickAdd.Save(_Context.Memory, scope, text, _Context.HookWorkingDirectory) + " /memory lists memories.");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("⚠ Could not save the memory: " + ex.Message);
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
                _Shell.WriteNotice("Memory is turned off (settings.json: memoryEnabled).");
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
                            _Shell.WriteNotice("⚠ Name a memory: /memory " + verb + " <name>.");
                            return;
                        }

                        Mux.Core.Memory.MemoryEntry? entry = _Context.Memory.Get(rest, null, _Context.HookWorkingDirectory);
                        if (entry == null)
                        {
                            _Shell.WriteNotice("⚠ No memory named '" + rest + "'. /memory lists them.");
                            return;
                        }

                        if (verb == "show")
                        {
                            _Shell.WriteNotice("── " + entry.Slug + " (" + TuiPresentation.ScopeLabel(entry.Scope) + ", updated " + entry.UpdatedUtc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC) ──");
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
                        _Shell.WriteNotice("✓ Deleted " + TuiPresentation.ScopeLabel(entry.Scope) + " memory '" + entry.Slug + "'.");
                        return;
                    case "clear":
                        bool confirmed = rest.IndexOf("--yes", StringComparison.OrdinalIgnoreCase) >= 0;
                        Mux.Core.Memory.MemoryScopeEnum scope = rest.IndexOf("global", StringComparison.OrdinalIgnoreCase) >= 0
                            ? Mux.Core.Memory.MemoryScopeEnum.Global
                            : Mux.Core.Memory.MemoryScopeEnum.Project;
                        int count = _Context.Memory.List(scope, _Context.HookWorkingDirectory).Count;
                        if (count == 0)
                        {
                            _Shell.WriteNotice("No " + TuiPresentation.ScopeLabel(scope) + " memories to clear.");
                            return;
                        }

                        if (!confirmed)
                        {
                            _Shell.WriteNotice("⚠ This deletes " + count + " " + TuiPresentation.ScopeLabel(scope) + (count == 1 ? " memory" : " memories") + ". Confirm with /memory clear " + (scope == Mux.Core.Memory.MemoryScopeEnum.Global ? "global " : string.Empty) + "--yes");
                            return;
                        }

                        _Shell.WriteNotice("✓ Cleared " + _Context.Memory.Clear(scope, _Context.HookWorkingDirectory) + " " + TuiPresentation.ScopeLabel(scope) + " memories.");
                        return;
                    default:
                        _Shell.WriteNotice("Usage: /memory [list | show <name> | edit <name> | delete <name> | clear [global] [--yes]]. Start a prompt with # to remember a line (#global for every project).");
                        return;
                }
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("⚠ Memory error: " + ex.Message);
            }
        }

        #endregion

        #region Private-Methods

        private void WriteMemoryList()
        {
            List<Mux.Core.Memory.MemoryEntry> entries = _Context.Memory!.ListAll(_Context.HookWorkingDirectory);
            if (entries.Count == 0)
            {
                _Shell.WriteNotice("No memories yet. Start a prompt with # to remember a line, or ask the model to remember something.");
                return;
            }

            _Shell.WriteNotice("Memories (" + entries.Count + "):");
            foreach (Mux.Core.Memory.MemoryEntry entry in entries)
            {
                _Shell.WriteNotice("  [" + TuiPresentation.ScopeLabel(entry.Scope) + "] " + entry.Slug + ": " + TuiPresentation.Truncate(entry.Description, 90));
            }

            _Shell.WriteNotice("/memory show|edit|delete <name>; /memory clear [global] --yes.");
        }

        private async Task EditMemoryAsync(Mux.Core.Memory.MemoryEntry entry)
        {
            SkillEditorModal editor = new SkillEditorModal(entry.Slug + " (memory)", entry.Content);
            _Shell.App.Modals.Push(editor);
            object? result = await editor.Completion.ConfigureAwait(false);
            if (!(result is string edited) || string.Equals(edited, entry.Content, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                _Context.Memory!.Save(entry.Slug, entry.Description, edited, entry.Scope, _Context.HookWorkingDirectory, out _);
                _Shell.WriteNotice("✓ Saved memory '" + entry.Slug + "'.");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("⚠ Could not save the memory: " + ex.Message);
            }
        }

        #endregion
    }
}
