namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Skills;
    using TUIKit.Modals;

    /// <summary>
    /// The skills manager of the interactive shell: listing, invoking, editing, categorizing, and trusting skills.
    /// </summary>
    internal sealed class TuiSkillsController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private string? _SkillCategoryFilter;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiSkillsController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiSkillsController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Opens the skills manager.
        /// </summary>
        internal void OpenSkillsModal()
        {
            if (_Context.SkillRuntime == null)
            {
                _Shell.WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            List<SkillStatus> statuses = _Context.SkillRuntime.GetStatus();
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                statuses = statuses.FindAll(s => string.Equals(s.Category, _SkillCategoryFilter, StringComparison.Ordinal));
            }

            List<string> options = new List<string>();
            List<SkillMenuAction> actions = new List<SkillMenuAction>();

            int enabledCount = 0;
            int invalidCount = 0;
            foreach (SkillStatus status in statuses)
            {
                if (status.Valid && status.Enabled) enabledCount++;
                if (!status.Valid) invalidCount++;

                string glyph = !status.Valid ? "⚠" : (status.Enabled ? "●" : "○");
                string tags = status.Tags.Count > 0 ? "  [" + string.Join(", ", status.Tags) + "]" : string.Empty;
                string plural = status.CommandCount == 1 ? string.Empty : "s";
                options.Add($"{glyph} {status.Title}  · {status.Category}{(status.CategoryOverridden ? "*" : string.Empty)}  ({status.CommandCount} command{plural}){tags}{SlashCollisionNote(status.Name)}");
                actions.Add(SkillMenuAction.Manage);
            }

            // Project skills (checked into the repository) are listed read-only after the user library, with
            // their trust state, so the inventory explains why a repository skill is or is not available.
            List<SkillStatus> projectStatuses = new List<SkillStatus>();
            foreach (SkillStatus status in _Context.SkillRuntime.GetStatus(_Context.HookWorkingDirectory))
            {
                if (status.Scope == "project")
                {
                    projectStatuses.Add(status);
                }
            }

            if (projectStatuses.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(SkillMenuAction.None);
                foreach (SkillStatus status in projectStatuses)
                {
                    string glyph = !status.Valid ? "⚠" : (status.CommandsBlocked ? "⊘" : (status.Enabled ? "●" : "○"));
                    string note = status.CommandsBlocked ? "  blocked until trusted" : (status.ShadowsUserSkill ? "  overrides user skill" : string.Empty);
                    options.Add($"{glyph} {status.Title}  [project]{note}{SlashCollisionNote(status.Name)}");
                    actions.Add(SkillMenuAction.ProjectInfo);
                    statuses.Add(status);
                }

                options.Add("⚑ Trust this project's skills…");
                actions.Add(SkillMenuAction.Trust);
            }

            if (statuses.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(SkillMenuAction.None);
            }

            options.Add("▾ Filter by category…");
            actions.Add(SkillMenuAction.Filter);
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                options.Add("✕ Show every category");
                actions.Add(SkillMenuAction.ClearFilter);
            }

            options.Add("+ New skill…");
            actions.Add(SkillMenuAction.New);
            options.Add("⬇ Import skill…");
            actions.Add(SkillMenuAction.Import);
            options.Add("▣ Skill packs…");
            actions.Add(SkillMenuAction.Packs);
            options.Add("↻ Reload skills");
            actions.Add(SkillMenuAction.Reload);

            string title = statuses.Count == 0
                ? "Skills: none yet"
                : $"Skills: {statuses.Count} ({enabledCount} on, {invalidCount} invalid)";
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                title += " · category " + _SkillCategoryFilter;
            }
            WideSelectModal modal = WideSelectModal.Fit(title, options);
            _Shell.App.Modals.Push(modal);
            _ = ResolveSkillsModalAsync(modal, statuses, actions);
        }

        /// <summary>
        /// Handles <c>/trust</c>: shows or changes the trust decision for project skills.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void HandleTrustArgument(string argument)
        {
            if (_Context.SkillRuntime == null)
            {
                _Shell.WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            string root = SkillRuntime.ResolveProjectRoot(_Context.HookWorkingDirectory) ?? _Context.HookWorkingDirectory;
            if (string.IsNullOrWhiteSpace(argument))
            {
                SkillCatalogView? view = _Context.SkillRuntime.GetView(_Context.HookWorkingDirectory);
                string level = view == null ? "unknown" : ProjectTrustStore.ToWireName(view.TrustLevel);
                _Shell.WriteNotice($"Project skill trust for {root}: {level}. Use /trust all, /trust playbooks, /trust ignore, or /trust reset.");
                return;
            }

            if (!ProjectTrustStore.TryParseLevel(argument, out Mux.Core.Enums.ProjectTrustLevelEnum parsed))
            {
                _Shell.WriteNotice($"⚠ Unknown trust level '{argument}'. Use all, playbooks, ignore, or reset.");
                return;
            }

            try
            {
                string recorded = _Context.SkillRuntime.SetProjectTrust(_Context.HookWorkingDirectory, parsed);
                _Shell.WriteNotice($"Project skill trust for {recorded} set to {ProjectTrustStore.ToWireName(parsed)}.");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                _Shell.WriteNotice("⚠ Could not record trust: " + ex.Message);
            }
        }

        /// <summary>
        /// Expands "/&lt;skill&gt; args" into the skill's instructions and submits it as a normal turn. Returns false
        /// when no usable, user-invocable skill has that name, so the caller can report an unknown command.
        /// </summary>
        internal bool TryInvokeSkill(string input)
        {
            if (_Context.SkillRuntime == null || !SkillInvocationExpander.TryParse(input, out string name, out string arguments))
            {
                return false;
            }

            if (!_Context.SkillRuntime.TryGetSkill(name, _Context.HookWorkingDirectory, out Skill skill) || !skill.Manifest.UserInvocable)
            {
                return false;
            }

            SkillInvocation invocation = SkillInvocationExpander.Expand(skill, arguments);
            _Shell.WriteNotice(arguments.Length > 0 ? $"Running skill /{name} {arguments}" : $"Running skill /{name}");
            _Controllers.Turns.EnqueueOrRun(invocation.Prompt);
            return true;
        }

        /// <summary>
        /// "/skills" with arguments: "category &lt;name&gt; [&lt;category&gt;|--clear]" sets or clears a category,
        /// "filter &lt;category&gt;" opens the inventory filtered, and anything else opens the inventory.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void HandleSkillsArgument(string argument)
        {
            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
            {
                OpenSkillsModal();
                return;
            }

            string verb = parts[0].ToLowerInvariant();
            if (verb == "filter" || verb == "categories")
            {
                _SkillCategoryFilter = parts.Length > 1 ? SkillCategories.Normalize(parts[1]) : null;
                if (verb == "categories" || _SkillCategoryFilter == null)
                {
                    List<SkillCategoryCount> counts = CountSkillCategories();
                    _Shell.WriteNotice(counts.Count == 0 ? "No skills." : "Skill categories: " + string.Join(", ", counts.ConvertAll(c => c.Category + " (" + c.Count + ")")));
                    if (verb == "categories") return;
                }

                OpenSkillsModal();
                return;
            }

            if (verb == "pack" || verb == "packs")
            {
                _Controllers.SkillPacks.HandlePacksArgument(parts.Length > 1 ? string.Join(' ', parts, 1, parts.Length - 1) : string.Empty);
                return;
            }

            if (verb != "category")
            {
                _Shell.WriteNotice("Usage: /skills [category <name> [<category>|--clear] | filter <category> | categories]");
                return;
            }

            if (parts.Length < 2)
            {
                _Shell.WriteNotice("Usage: /skills category <name> [<category>|--clear]");
                return;
            }

            string name = parts[1];
            SkillStatus? status = _Context.SkillRuntime?.GetStatus().Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (status == null)
            {
                _Shell.WriteNotice("⚠ No skill named '" + name + "'.");
                return;
            }

            if (parts.Length < 3)
            {
                _Shell.WriteNotice(status.Name + ": " + status.Category + (status.CategoryOverridden ? " (override)" : string.Empty));
                return;
            }

            ApplySkillCategory(status.Name, string.Equals(parts[2], "--clear", StringComparison.OrdinalIgnoreCase) ? null : parts[2]);
        }

        #endregion

        #region Private-Methods

        private async Task ResolveSkillsModalAsync(WideSelectModal modal, List<SkillStatus> statuses, List<SkillMenuAction> actions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= actions.Count)
            {
                return;
            }

            switch (actions[index])
            {
                case SkillMenuAction.Manage:
                    await ManageSkillAsync(statuses[index]).ConfigureAwait(false);
                    break;
                case SkillMenuAction.ProjectInfo:
                    ShowProjectSkillInfo(TuiPresentation.StatusForRow(statuses, actions, index));
                    break;
                case SkillMenuAction.Trust:
                    await ChooseProjectTrustAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.New:
                    await NewSkillWizardAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.Import:
                    await ImportSkillAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.Filter:
                    await PickSkillCategoryFilterAsync().ConfigureAwait(false);
                    break;
                case SkillMenuAction.ClearFilter:
                    _SkillCategoryFilter = null;
                    OpenSkillsModal();
                    break;
                case SkillMenuAction.Packs:
                    _Controllers.SkillPacks.OpenPacksModal();
                    break;
                case SkillMenuAction.Reload:
                    _Context.SkillRuntime?.RequestRefresh();
                    _Shell.WriteNotice("Re-scanning skills…");
                    break;
                case SkillMenuAction.None:
                default:
                    break;
            }
        }

        // A skill whose name matches a built-in or custom command cannot be invoked by name, because commands
        // win. The inventory says so rather than letting "/name" silently run something else.
        private string SlashCollisionNote(string skillName)
        {
            foreach (CommandDescriptor descriptor in _Context.Catalog.Commands)
            {
                if (descriptor.MatchesSlash(skillName))
                {
                    return $"  (/{skillName} runs the '{descriptor.Title}' command)";
                }
            }

            return string.Empty;
        }

        private void ShowProjectSkillInfo(SkillStatus status)
        {
            string root = SkillRuntime.ResolveProjectRoot(_Context.HookWorkingDirectory) ?? _Context.HookWorkingDirectory;
            _Shell.WriteNotice($"Project skill '{status.Name}' ({status.Title}) from {root}");
            _Shell.WriteNotice(status.CommandsBlocked
                ? "  Its commands are blocked until you trust this project: /trust all (or /trust playbooks to keep it blocked)."
                : $"  {status.CommandCount} command(s); edit it in the repository. Invoke it with /{status.Name}{(status.ArgumentHint.Length > 0 ? " " + status.ArgumentHint : string.Empty)}.");
            if (!status.Valid && status.Error != null)
            {
                _Shell.WriteNotice("  ⚠ " + status.Error);
            }

            foreach (string warning in status.Warnings)
            {
                _Shell.WriteNotice("  note: " + warning);
            }
        }

        private async Task ChooseProjectTrustAsync()
        {
            List<string> options = new List<string>
            {
                "Trust all project skills (allow their commands to run)",
                "Trust playbooks only (keep skills with commands blocked)",
                "Ignore this project's skills",
                "Forget the decision"
            };

            WideSelectModal modal = WideSelectModal.Fit("Trust this project's skills?", options);
            _Shell.App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            string[] levels = { "all", "playbooks", "ignore", "reset" };
            if (index >= 0 && index < levels.Length)
            {
                HandleTrustArgument(levels[index]);
            }
        }

        private async Task ManageSkillAsync(SkillStatus status)
        {
            List<string> actions = new List<string>
            {
                "View",
                "Edit",
                status.Enabled ? "Disable" : "Enable",
                "Duplicate",
                "Remove",
                "Set category… (now " + status.Category + (status.CategoryOverridden ? ", overridden" : string.Empty) + ")"
            };

            WideSelectModal pick = WideSelectModal.Fit($"{status.Title}: action", actions);
            _Shell.App.Modals.Push(pick);
            object? result = await pick.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0)
            {
                return;
            }

            switch (index)
            {
                case 0:
                    ViewSkill(status);
                    break;
                case 1:
                    await EditSkillAsync(status).ConfigureAwait(false);
                    break;
                case 2:
                    ToggleSkill(status);
                    break;
                case 3:
                    await DuplicateSkillAsync(status).ConfigureAwait(false);
                    break;
                case 4:
                    await RemoveSkillAsync(status).ConfigureAwait(false);
                    break;
                case 5:
                    await SetSkillCategoryAsync(status).ConfigureAwait(false);
                    break;
                default:
                    break;
            }
        }

        // Lists the categories that have skills, with counts, and reopens the inventory filtered to the choice.
        private async Task PickSkillCategoryFilterAsync()
        {
            List<SkillCategoryCount> counts = CountSkillCategories();
            if (counts.Count == 0)
            {
                _Shell.WriteNotice("No skills to filter.");
                return;
            }

            List<string> options = counts.ConvertAll(c => c.Category + "  (" + c.Count + ")");
            WideSelectModal pick = WideSelectModal.Fit("Filter skills by category", options);
            _Shell.App.Modals.Push(pick);
            object? result = await pick.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= counts.Count)
            {
                return;
            }

            _SkillCategoryFilter = counts[index].Category;
            OpenSkillsModal();
        }

        private List<SkillCategoryCount> CountSkillCategories()
        {
            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SkillStatus status in _Context.SkillRuntime?.GetStatus() ?? new List<SkillStatus>())
            {
                map[status.Category] = map.TryGetValue(status.Category, out int n) ? n + 1 : 1;
            }

            List<SkillCategoryCount> counts = new List<SkillCategoryCount>();
            foreach (KeyValuePair<string, int> pair in map)
            {
                counts.Add(new SkillCategoryCount { Category = pair.Key, Count = pair.Value, Known = SkillCategories.IsKnown(pair.Key) });
            }

            counts.Sort((SkillCategoryCount a, SkillCategoryCount b) => SkillCategories.Order(a.Category) != SkillCategories.Order(b.Category)
                ? SkillCategories.Order(a.Category).CompareTo(SkillCategories.Order(b.Category))
                : string.CompareOrdinal(a.Category, b.Category));
            return counts;
        }

        // Offers the canonical categories, a custom value, and clearing the override. The override is stored in
        // skills.json; SKILL.md is never rewritten.
        private async Task SetSkillCategoryAsync(SkillStatus status)
        {
            List<string> options = new List<string>();
            foreach (string known in SkillCategories.Known)
            {
                options.Add(known + (string.Equals(known, status.Category, StringComparison.Ordinal) ? "  ✓" : string.Empty));
            }

            options.Add("Custom…");
            options.Add("Clear override (use the SKILL.md category)");
            WideSelectModal pick = WideSelectModal.Fit(status.Title + " · category", options);
            _Shell.App.Modals.Push(pick);
            object? result = await pick.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0)
            {
                return;
            }

            string? category;
            if (index < SkillCategories.Known.Count)
            {
                category = SkillCategories.Known[index];
            }
            else if (index == SkillCategories.Known.Count)
            {
                PromptModal prompt = new PromptModal("Category for " + status.Name + " (kebab-case)", status.Category);
                _Shell.App.Modals.Push(prompt);
                object? typed = await prompt.Completion.ConfigureAwait(false);
                if (!(typed is string text) || string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                category = text;
            }
            else
            {
                category = null;
            }

            ApplySkillCategory(status.Name, category);
        }

        private void ApplySkillCategory(string name, string? category)
        {
            if (_Context.SkillRuntime == null)
            {
                _Shell.WriteNotice("Skills are disabled (settings.json: skillsEnabled).");
                return;
            }

            try
            {
                string? stored = new SkillManager(_Context.SkillRuntime.SkillsDirectory).SetCategory(name, category);
                _Context.SkillRuntime.RequestRefresh();
                _Shell.WriteNotice(stored == null ? $"✓ Cleared the category override for {name}." : $"✓ {name} is now in category {stored}.");
            }
            catch (ArgumentException ex)
            {
                _Shell.WriteNotice("⚠ " + ex.Message.Split(" (Parameter")[0]);
            }
        }

        private async Task EditSkillAsync(SkillStatus status)
        {
            string path = Path.Combine(_Context.SkillRuntime!.SkillsDirectory, status.Name, "SKILL.md");
            string original;
            try
            {
                original = File.ReadAllText(path);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Could not open skill for editing: " + ex.Message);
                return;
            }

            SkillEditorModal editor = new SkillEditorModal(status.Name + ": SKILL.md", original);
            _Shell.App.Modals.Push(editor);
            object? result = await editor.Completion.ConfigureAwait(false);
            if (!(result is string edited) || string.Equals(edited, original, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                File.WriteAllText(path, edited);
                _Context.SkillRuntime.RequestRefresh();

                Skill reloaded = new SkillLoader(_Context.SkillRuntime.SkillsDirectory).Load(Path.Combine(_Context.SkillRuntime.SkillsDirectory, status.Name));
                if (reloaded.IsValid)
                {
                    _Shell.WriteNotice($"Saved {status.Name}.");
                }
                else
                {
                    string reason = reloaded.Validation.Errors.Count > 0 ? reloaded.Validation.Errors[0] : "unknown error";
                    _Shell.WriteNotice($"Saved {status.Name}, but it is now invalid: {reason}");
                }
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Save failed: " + ex.Message);
            }
        }

        private void ViewSkill(SkillStatus status)
        {
            string path = Path.Combine(_Context.SkillRuntime!.SkillsDirectory, status.Name, "SKILL.md");
            string markdown;
            try
            {
                markdown = TuiPresentation.SkillMarkdownForDisplay(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                markdown = "Could not read SKILL.md: " + ex.Message;
            }

            if (!status.Valid && status.Error != null)
            {
                markdown = "> ⚠ " + status.Error + "\n\n" + markdown;
            }

            _Shell.App.Modals.Push(new MarkdownBoxModal(status.Name, markdown));
        }

        private void ToggleSkill(SkillStatus status)
        {
            try
            {
                new SkillManager(_Context.SkillRuntime!.SkillsDirectory).SetEnabled(status.Name, !status.Enabled);
                _Context.SkillRuntime.RequestRefresh();
                _Shell.WriteNotice($"{(status.Enabled ? "Disabled" : "Enabled")} skill {status.Name}.");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Skill update failed: " + ex.Message);
            }
        }

        private async Task DuplicateSkillAsync(SkillStatus status)
        {
            PromptModal prompt = new PromptModal("Duplicate as (new id)", status.Name + "-copy");
            _Shell.App.Modals.Push(prompt);
            object? result = await prompt.Completion.ConfigureAwait(false);
            string newId = (result as string ?? string.Empty).Trim();
            if (newId.Length == 0)
            {
                return;
            }

            try
            {
                string sourceDir = Path.Combine(_Context.SkillRuntime!.SkillsDirectory, status.Name);
                new SkillManager(_Context.SkillRuntime.SkillsDirectory).Import(sourceDir, newId);
                _Context.SkillRuntime.RequestRefresh();
                _Shell.WriteNotice($"Duplicated {status.Name} to {newId}.");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Duplicate failed: " + ex.Message);
            }
        }

        private async Task RemoveSkillAsync(SkillStatus status)
        {
            MessageModal confirm = new MessageModal("Remove skill", $"Remove '{status.Name}' and its files?", new List<string> { "Remove", "Cancel" });
            _Shell.App.Modals.Push(confirm);
            object? result = await confirm.Completion.ConfigureAwait(false);
            if (!(result is int c) || c != 0)
            {
                return;
            }

            try
            {
                new SkillManager(_Context.SkillRuntime!.SkillsDirectory).Remove(status.Name);
                _Context.SkillRuntime.RequestRefresh();
                _Shell.WriteNotice($"Removed skill {status.Name}.");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Remove failed: " + ex.Message);
            }
        }

        private async Task NewSkillWizardAsync()
        {
            SkillManager manager = new SkillManager(_Context.SkillRuntime!.SkillsDirectory);

            PromptModal idPrompt = new PromptModal("New skill: id (lowercase-hyphenated)", string.Empty);
            _Shell.App.Modals.Push(idPrompt);
            string id = ((await idPrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();
            if (id.Length == 0)
            {
                return;
            }

            if (!SkillManager.IsValidId(id))
            {
                _Shell.WriteNotice($"'{id}' is not a valid skill id (use lowercase and hyphens).");
                return;
            }

            if (manager.Exists(id))
            {
                _Shell.WriteNotice($"A skill named '{id}' already exists.");
                return;
            }

            PromptModal titlePrompt = new PromptModal("New skill: title", id);
            _Shell.App.Modals.Push(titlePrompt);
            string skillTitle = ((await titlePrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();

            PromptModal descPrompt = new PromptModal("New skill: description", string.Empty);
            _Shell.App.Modals.Push(descPrompt);
            string description = ((await descPrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();

            WideSelectModal mutatingPick = WideSelectModal.Fit("New skill: behavior", new List<string> { "Read-only (no writes)", "Mutating (writes; needs approval)" });
            _Shell.App.Modals.Push(mutatingPick);
            object? mutatingResult = await mutatingPick.Completion.ConfigureAwait(false);
            int mutatingIndex = mutatingResult is int m ? m : 0;
            if (mutatingIndex < 0)
            {
                return;
            }

            List<string> interpreters = new List<string> { "pwsh", "bash", "python", "node", "sh", "dotnet-script" };
            WideSelectModal interpreterPick = WideSelectModal.Fit("New skill: interpreter", interpreters);
            _Shell.App.Modals.Push(interpreterPick);
            object? interpreterResult = await interpreterPick.Completion.ConfigureAwait(false);
            int interpreterIndex = interpreterResult is int i ? i : -1;
            if (interpreterIndex < 0 || interpreterIndex >= interpreters.Count)
            {
                return;
            }

            SkillScaffold scaffold = new SkillScaffold
            {
                Id = id,
                Title = skillTitle,
                Description = description,
                Mutating = mutatingIndex == 1,
                Interpreter = interpreters[interpreterIndex]
            };

            try
            {
                string dir = manager.Create(scaffold);
                _Context.SkillRuntime.RequestRefresh();
                _Shell.WriteNotice($"Created skill {id}. Edit {Path.Combine(dir, "SKILL.md")} to build it out.");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Create failed: " + ex.Message);
            }
        }

        private async Task ImportSkillAsync()
        {
            PromptModal prompt = new PromptModal("Import skill: source directory path", string.Empty);
            _Shell.App.Modals.Push(prompt);
            object? result = await prompt.Completion.ConfigureAwait(false);
            string path = (result as string ?? string.Empty).Trim();
            if (path.Length == 0)
            {
                return;
            }

            try
            {
                string id = new SkillManager(_Context.SkillRuntime!.SkillsDirectory).Import(path, null);
                _Context.SkillRuntime.RequestRefresh();
                _Shell.WriteNotice($"Imported skill {id}.");
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Import failed: " + ex.Message);
            }
        }

        #endregion
    }
}
