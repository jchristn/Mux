namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Skills;
    using Mux.Localization;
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
                _Shell.WriteNotice(Loc.T("tui.skills.disabled"));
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
                string commands = Loc.Plural("tui.skills.commandCount", status.CommandCount);
                options.Add($"{glyph} {status.Title}  · {status.Category}{(status.CategoryOverridden ? "*" : string.Empty)}  ({commands}){tags}{SlashCollisionNote(status.Name)}");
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
                    string note = status.CommandsBlocked ? "  " + Loc.T("tui.skills.blockedUntilTrusted") : (status.ShadowsUserSkill ? "  " + Loc.T("tui.skills.overridesUserSkill") : string.Empty);
                    options.Add($"{glyph} {status.Title}  {Loc.T("tui.skills.projectTag")}{note}{SlashCollisionNote(status.Name)}");
                    actions.Add(SkillMenuAction.ProjectInfo);
                    statuses.Add(status);
                }

                options.Add(Loc.T("tui.skills.trustMenuItem"));
                actions.Add(SkillMenuAction.Trust);
            }

            if (statuses.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(SkillMenuAction.None);
            }

            options.Add(Loc.T("tui.skills.filterMenuItem"));
            actions.Add(SkillMenuAction.Filter);
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                options.Add(Loc.T("tui.skills.clearFilterMenuItem"));
                actions.Add(SkillMenuAction.ClearFilter);
            }

            options.Add(Loc.T("tui.skills.newMenuItem"));
            actions.Add(SkillMenuAction.New);
            options.Add(Loc.T("tui.skills.importMenuItem"));
            actions.Add(SkillMenuAction.Import);
            options.Add(Loc.T("tui.skills.packsMenuItem"));
            actions.Add(SkillMenuAction.Packs);
            options.Add(Loc.T("tui.skills.reloadMenuItem"));
            actions.Add(SkillMenuAction.Reload);

            string title = statuses.Count == 0
                ? Loc.T("tui.skills.titleEmpty")
                : Loc.T("tui.skills.title", statuses.Count, enabledCount, invalidCount);
            if (!string.IsNullOrEmpty(_SkillCategoryFilter))
            {
                title += Loc.T("tui.skills.titleCategoryFilter", _SkillCategoryFilter);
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
                _Shell.WriteNotice(Loc.T("tui.skills.disabled"));
                return;
            }

            string root = SkillRuntime.ResolveProjectRoot(_Context.HookWorkingDirectory) ?? _Context.HookWorkingDirectory;
            if (string.IsNullOrWhiteSpace(argument))
            {
                SkillCatalogView? view = _Context.SkillRuntime.GetView(_Context.HookWorkingDirectory);
                string level = view == null ? Loc.T("tui.skills.trustUnknown") : ProjectTrustStore.ToWireName(view.TrustLevel);
                _Shell.WriteNotice(Loc.T("tui.skills.trustStatus", root, level));
                return;
            }

            if (!ProjectTrustStore.TryParseLevel(argument, out Mux.Core.Enums.ProjectTrustLevelEnum parsed))
            {
                _Shell.WriteNotice(Loc.T("tui.skills.trustUnknownLevel", argument));
                return;
            }

            try
            {
                string recorded = _Context.SkillRuntime.SetProjectTrust(_Context.HookWorkingDirectory, parsed);
                _Shell.WriteNotice(Loc.T("tui.skills.trustSet", recorded, ProjectTrustStore.ToWireName(parsed)));
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.trustFailed", ex.Message));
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
            _Shell.WriteNotice(arguments.Length > 0 ? Loc.T("tui.skills.runningWithArguments", name, arguments) : Loc.T("tui.skills.running", name));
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
                    _Shell.WriteNotice(counts.Count == 0 ? Loc.T("tui.skills.none") : Loc.T("tui.skills.categoryList", string.Join(", ", counts.ConvertAll(c => Loc.T("tui.skills.categoryCount", c.Category, c.Count)))));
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
                _Shell.WriteNotice(Loc.T("tui.skills.usage"));
                return;
            }

            if (parts.Length < 2)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.usageCategory"));
                return;
            }

            string name = parts[1];
            SkillStatus? status = _Context.SkillRuntime?.GetStatus().Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (status == null)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.notFound", name));
                return;
            }

            if (parts.Length < 3)
            {
                _Shell.WriteNotice(status.CategoryOverridden ? Loc.T("tui.skills.categoryOverridden", status.Name, status.Category) : Loc.T("tui.skills.categoryShow", status.Name, status.Category));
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
                    _Shell.WriteNotice(Loc.T("tui.skills.rescanning"));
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
                    return "  " + Loc.T("tui.skills.slashCollision", skillName, descriptor.Title);
                }
            }

            return string.Empty;
        }

        private void ShowProjectSkillInfo(SkillStatus status)
        {
            string root = SkillRuntime.ResolveProjectRoot(_Context.HookWorkingDirectory) ?? _Context.HookWorkingDirectory;
            _Shell.WriteNotice(Loc.T("tui.skills.projectInfo", status.Name, status.Title, root));
            _Shell.WriteNotice(status.CommandsBlocked
                ? "  " + Loc.T("tui.skills.projectInfoBlocked")
                : "  " + Loc.Plural("tui.skills.projectInfoCommands", status.CommandCount, status.Name + (status.ArgumentHint.Length > 0 ? " " + status.ArgumentHint : string.Empty)));
            if (!status.Valid && status.Error != null)
            {
                _Shell.WriteNotice("  ⚠ " + status.Error);
            }

            foreach (string warning in status.Warnings)
            {
                _Shell.WriteNotice("  " + Loc.T("tui.skills.warningNote", warning));
            }
        }

        private async Task ChooseProjectTrustAsync()
        {
            List<string> options = new List<string>
            {
                Loc.T("tui.skills.trustOptionAll"),
                Loc.T("tui.skills.trustOptionPlaybooks"),
                Loc.T("tui.skills.trustOptionIgnore"),
                Loc.T("tui.skills.trustOptionReset")
            };

            WideSelectModal modal = WideSelectModal.Fit(Loc.T("tui.skills.trustTitle"), options);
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
                Loc.T("tui.skills.actionView"),
                Loc.T("tui.skills.actionEdit"),
                status.Enabled ? Loc.T("tui.skills.actionDisable") : Loc.T("tui.skills.actionEnable"),
                Loc.T("tui.skills.actionDuplicate"),
                Loc.T("tui.skills.actionRemove"),
                status.CategoryOverridden ? Loc.T("tui.skills.actionSetCategoryOverridden", status.Category) : Loc.T("tui.skills.actionSetCategory", status.Category)
            };

            WideSelectModal pick = WideSelectModal.Fit(Loc.T("tui.skills.actionTitle", status.Title), actions);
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
                _Shell.WriteNotice(Loc.T("tui.skills.noneToFilter"));
                return;
            }

            List<string> options = counts.ConvertAll(c => c.Category + "  (" + c.Count + ")");
            WideSelectModal pick = WideSelectModal.Fit(Loc.T("tui.skills.filterTitle"), options);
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

            options.Add(Loc.T("tui.skills.categoryCustom"));
            options.Add(Loc.T("tui.skills.categoryClearOverride"));
            WideSelectModal pick = WideSelectModal.Fit(Loc.T("tui.skills.categoryTitle", status.Title), options);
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
                PromptModal prompt = new PromptModal(Loc.T("tui.skills.categoryPrompt", status.Name), status.Category);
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
                _Shell.WriteNotice(Loc.T("tui.skills.disabled"));
                return;
            }

            try
            {
                string? stored = new SkillManager(_Context.SkillRuntime.SkillsDirectory).SetCategory(name, category);
                _Context.SkillRuntime.RequestRefresh();
                _Shell.WriteNotice(stored == null ? Loc.T("tui.skills.categoryCleared", name) : Loc.T("tui.skills.categorySet", name, stored));
            }
            catch (ArgumentException ex)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.error", ex.Message.Split(" (Parameter")[0]));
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
                _Shell.WriteNotice(Loc.T("tui.skills.editOpenFailed", ex.Message));
                return;
            }

            SkillEditorModal editor = new SkillEditorModal(Loc.T("tui.skills.editorTitle", status.Name), original);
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
                    _Shell.WriteNotice(Loc.T("tui.skills.saved", status.Name));
                }
                else
                {
                    string reason = reloaded.Validation.Errors.Count > 0 ? reloaded.Validation.Errors[0] : Loc.T("tui.skills.unknownError");
                    _Shell.WriteNotice(Loc.T("tui.skills.savedInvalid", status.Name, reason));
                }
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.saveFailed", ex.Message));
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
                markdown = Loc.T("tui.skills.readFailed", ex.Message);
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
                _Shell.WriteNotice(status.Enabled ? Loc.T("tui.skills.disabledSkill", status.Name) : Loc.T("tui.skills.enabledSkill", status.Name));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.updateFailed", ex.Message));
            }
        }

        private async Task DuplicateSkillAsync(SkillStatus status)
        {
            PromptModal prompt = new PromptModal(Loc.T("tui.skills.duplicatePrompt"), status.Name + "-copy");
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
                _Shell.WriteNotice(Loc.T("tui.skills.duplicated", status.Name, newId));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.duplicateFailed", ex.Message));
            }
        }

        private async Task RemoveSkillAsync(SkillStatus status)
        {
            MessageModal confirm = new MessageModal(Loc.T("tui.skills.removeTitle"), Loc.T("tui.skills.removeConfirm", status.Name), new List<string> { Loc.T("tui.skills.actionRemove"), Loc.T("tui.skills.cancel") });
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
                _Shell.WriteNotice(Loc.T("tui.skills.removed", status.Name));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.removeFailed", ex.Message));
            }
        }

        private async Task NewSkillWizardAsync()
        {
            SkillManager manager = new SkillManager(_Context.SkillRuntime!.SkillsDirectory);

            PromptModal idPrompt = new PromptModal(Loc.T("tui.skills.newIdPrompt"), string.Empty);
            _Shell.App.Modals.Push(idPrompt);
            string id = ((await idPrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();
            if (id.Length == 0)
            {
                return;
            }

            if (!SkillManager.IsValidId(id))
            {
                _Shell.WriteNotice(Loc.T("tui.skills.invalidId", id));
                return;
            }

            if (manager.Exists(id))
            {
                _Shell.WriteNotice(Loc.T("tui.skills.alreadyExists", id));
                return;
            }

            PromptModal titlePrompt = new PromptModal(Loc.T("tui.skills.newTitlePrompt"), id);
            _Shell.App.Modals.Push(titlePrompt);
            string skillTitle = ((await titlePrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();

            PromptModal descPrompt = new PromptModal(Loc.T("tui.skills.newDescriptionPrompt"), string.Empty);
            _Shell.App.Modals.Push(descPrompt);
            string description = ((await descPrompt.Completion.ConfigureAwait(false)) as string ?? string.Empty).Trim();

            WideSelectModal mutatingPick = WideSelectModal.Fit(Loc.T("tui.skills.newBehaviorTitle"), new List<string> { Loc.T("tui.skills.behaviorReadOnly"), Loc.T("tui.skills.behaviorMutating") });
            _Shell.App.Modals.Push(mutatingPick);
            object? mutatingResult = await mutatingPick.Completion.ConfigureAwait(false);
            int mutatingIndex = mutatingResult is int m ? m : 0;
            if (mutatingIndex < 0)
            {
                return;
            }

            List<string> interpreters = new List<string> { "pwsh", "bash", "python", "node", "sh", "dotnet-script" };
            WideSelectModal interpreterPick = WideSelectModal.Fit(Loc.T("tui.skills.newInterpreterTitle"), interpreters);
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
                _Shell.WriteNotice(Loc.T("tui.skills.created", id, Path.Combine(dir, "SKILL.md")));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.createFailed", ex.Message));
            }
        }

        private async Task ImportSkillAsync()
        {
            PromptModal prompt = new PromptModal(Loc.T("tui.skills.importPrompt"), string.Empty);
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
                _Shell.WriteNotice(Loc.T("tui.skills.imported", id));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.skills.importFailed", ex.Message));
            }
        }

        #endregion
    }
}
