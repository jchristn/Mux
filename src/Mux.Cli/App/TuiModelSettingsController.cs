namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// Reasoning effort, the thinking display, the global settings form, and the system-prompt editor and
    /// catalog for the interactive shell.
    /// </summary>
    internal sealed class TuiModelSettingsController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private PromptProfile? _AppliedProfile;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiModelSettingsController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiModelSettingsController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Opens a modal reasoning-effort selector for the active endpoint. The chosen level is persisted to
        /// endpoints.json and applied to the running session so the next turn uses it.
        /// </summary>
        internal void OpenEffortSelector()
        {
            EndpointConfig? active = LoadActiveEndpoint();
            ReasoningLevelEnum? current = active?.ReasoningEffort?.Level;
            int selected = TuiPresentation.EffortIndexFor(current);

            // Off sends no reasoning field; None asks the provider to turn reasoning off. Extra high and Max map
            // to the provider's highest level where it lacks them.
            string[] names =
            {
                Loc.T("tui.effort.off"), Loc.T("tui.effort.none"), Loc.T("tui.effort.minimal"), Loc.T("tui.effort.low"),
                Loc.T("tui.effort.medium"), Loc.T("tui.effort.high"), Loc.T("tui.effort.extraHigh"), Loc.T("tui.effort.max")
            };
            List<string> labels = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                string marker = i == selected ? "● " : "  ";
                labels.Add(marker + names[i]);
            }

            EffortSelectModal modal = new EffortSelectModal(Loc.T("tui.effort.title"), labels, selected);
            _Shell.App.Modals.Push(modal);
            _ = ResolveEffortSelectorAsync(modal, active);
        }

        /// <summary>
        /// Opens the global settings editor. The current <see cref="MuxSettings"/> are loaded fresh from
        /// disk, edited in the modal, then persisted to <c>settings.json</c> and applied to the running
        /// session (via the settings-changed callback) so the run-affecting values take effect on the next
        /// turn. Per-model overrides continue to live in the endpoint editor, not here.
        /// </summary>
        internal void OpenSettingsModal()
        {
            MuxSettings settings;
            try
            {
                settings = SettingsLoader.LoadSettings();
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.model.settingsLoadFailed", ex.Message));
                return;
            }

            SettingsFormModal modal = new SettingsFormModal(Loc.T("tui.model.settingsTitle"), settings);
            _Shell.App.Modals.Push(modal);
            _ = ResolveSettingsModalAsync(modal);
        }

        /// <summary>
        /// Loads the active endpoint's configuration.
        /// </summary>
        /// <returns>The endpoint, or null when it cannot be found or loaded.</returns>
        internal EndpointConfig? LoadActiveEndpoint()
        {
            string name;
            string? id;
            lock (_Shell.Sync)
            {
                name = _Context.EndpointName;
                id = _Context.EndpointId;
            }

            List<EndpointConfig> endpoints = TuiEndpointController.LoadEndpointsSafe();
            return (string.IsNullOrEmpty(id) ? null : endpoints.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal)))
                ?? endpoints.Find(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Toggles whether the model's reasoning ("thinking") is displayed for the active endpoint,
        /// persists the choice to endpoints.json, and applies it to the running session.
        /// </summary>
        internal void ToggleThinking()
        {
            EndpointConfig? active = LoadActiveEndpoint();
            if (active == null)
            {
                _Shell.WriteNotice(Loc.T("tui.model.noActiveEndpointThinking"));
                return;
            }

            try
            {
                active = Stored(TuiEndpointController.Mutations().SetThinking(active.Id ?? string.Empty, !active.ShowThinking), active);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.saveFailed", ex.Message));
                return;
            }

            _Context.OnEndpointSelected?.Invoke(active);
            _Controllers.Endpoints.Active.NoteApplied(active);
            lock (_Shell.Sync)
            {
                _Context.ThinkingLabel = active.ShowThinking ? Loc.T("tui.model.thinkingOn") : Loc.T("tui.model.thinkingOff");
            }

            _Shell.WriteNotice(active.ShowThinking ? Loc.T("tui.model.thinkingDisplayOn", active.Name) : Loc.T("tui.model.thinkingDisplayOff", active.Name));
            _Shell.RefreshSidebar();
        }

        /// <summary>
        /// Computes the sidebar thinking label for an endpoint at startup.
        /// </summary>
        /// <param name="endpointName">The endpoint name.</param>
        /// <returns>The label.</returns>
        internal string InitialThinkingLabel(string endpointName)
        {
            try
            {
                foreach (EndpointConfig endpoint in TuiEndpointController.LoadEndpointsSafe())
                {
                    if (string.Equals(endpoint.Name, endpointName, StringComparison.OrdinalIgnoreCase))
                    {
                        return endpoint.ShowThinking ? Loc.T("tui.model.thinkingOn") : Loc.T("tui.model.thinkingOff");
                    }
                }
            }
            catch (Exception)
            {
                // The sidebar label is cosmetic; never fail construction over it.
            }

            return string.Empty;
        }

        /// <summary>
        /// Computes the sidebar reasoning-effort label for an endpoint at startup.
        /// </summary>
        /// <param name="endpointName">The endpoint name.</param>
        /// <returns>The label.</returns>
        internal string InitialEffortLabel(string endpointName)
        {
            try
            {
                foreach (EndpointConfig endpoint in TuiEndpointController.LoadEndpointsSafe())
                {
                    if (string.Equals(endpoint.Name, endpointName, StringComparison.OrdinalIgnoreCase))
                    {
                        return TuiPresentation.EffortLabelFor(endpoint);
                    }
                }
            }
            catch (Exception)
            {
                // The sidebar label is cosmetic; never fail construction over it.
            }

            return string.Empty;
        }

        /// <summary>
        /// Opens the prompt-profile editor. Empty fields are pre-filled with their built-in defaults so the
        /// user sees the effective prompt; on save, a field still equal to its default is stored empty
        /// (inherit), and the active profile is persisted and applied live.
        /// </summary>
        internal void OpenPromptEditor()
        {
            List<PromptProfile> stored = SettingsLoader.LoadPrompts();
            if (stored.Count == 0)
            {
                stored = new List<PromptProfile> { new PromptProfile { Name = "Default", IsActive = true } }; // i18n: ignore
            }

            List<PromptProfile> display = new List<PromptProfile>();
            foreach (PromptProfile p in stored)
            {
                display.Add(new PromptProfile
                {
                    Id = p.Id,
                    Name = p.Name,
                    IsActive = p.IsActive,
                    SystemPrompt = string.IsNullOrWhiteSpace(p.SystemPrompt) ? Defaults.SystemPrompt : p.SystemPrompt,
                    ToolsDisabledPrompt = string.IsNullOrWhiteSpace(p.ToolsDisabledPrompt) ? Defaults.ToolsDisabledSystemPrompt : p.ToolsDisabledPrompt,
                    CompactionPrompt = string.IsNullOrWhiteSpace(p.CompactionPrompt) ? Defaults.CompactionSystemPrompt : p.CompactionPrompt
                });
            }

            PromptEditorModal modal = new PromptEditorModal(display);
            _Shell.App.Modals.Push(modal);
            _ = ResolvePromptEditorAsync(modal, stored);
        }

        /// <summary>
        /// Opens the operational prompt catalog.
        /// </summary>
        internal void OpenPromptCatalog()
        {
            // The catalog modal applies each override in-process through PromptResolver as it is edited, so no
            // completion result needs to be persisted here.
            PromptCatalogModal modal = new PromptCatalogModal();
            _Shell.App.Modals.Push(modal);
        }

        /// <summary>
        /// Saves what the prompt editor changed (added, edited, and removed profiles, and which one is active) as one
        /// change against <c>prompts.json</c> as it is now, so profiles changed elsewhere meanwhile are kept, then
        /// applies the active profile to the session.
        /// </summary>
        /// <param name="stored">The profiles as the editor opened them.</param>
        /// <param name="edited">The profiles as the editor closed, with inherited fields stored empty.</param>
        /// <returns>The active profile as saved, or null when the save failed (a notice says why).</returns>
        internal PromptProfile? SavePromptEdits(List<PromptProfile> stored, List<PromptProfile> edited)
        {
            PromptProfile? active;
            try
            {
                active = PromptEditor().ApplyEdits(stored, edited).Find(p => p.IsActive);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.saveFailed", ex.Message));
                return null;
            }

            if (active == null) return null;
            _AppliedProfile = ConfigRecordFields.Copy(active);
            _Context.OnPromptProfileSelected?.Invoke(active);
            return active;
        }

        /// <summary>
        /// Takes the active prompt profile as stored now as the one the session runs on, before watching for changes.
        /// </summary>
        internal void BeginWatching()
        {
            try
            {
                _AppliedProfile = PromptEditor().Load().Find(p => p.IsActive);
            }
            catch (Exception)
            {
                _AppliedProfile = null;
            }
        }

        /// <summary>
        /// Follows a change to <c>prompts.json</c> made anywhere: when the active profile (or which profile is active)
        /// changed, it is applied to the session so the next turn uses it. A file that does not parse changes nothing.
        /// Call on the UI thread.
        /// </summary>
        internal void ReloadPromptProfile()
        {
            PromptProfile? active;
            try
            {
                active = PromptEditor().Load().Find(p => p.IsActive);
            }
            catch (Exception)
            {
                return;
            }

            if (active == null) return;
            if (_AppliedProfile != null && ConfigRecordFields.Differences(_AppliedProfile, active).Count == 0) return;
            _AppliedProfile = ConfigRecordFields.Copy(active);
            _Context.OnPromptProfileSelected?.Invoke(active);
            _Shell.WriteNotice(Loc.T("tui.model.promptProfileChanged", active.Name));
        }

        #endregion

        #region Private-Methods

        private async Task ResolveEffortSelectorAsync(EffortSelectModal modal, EndpointConfig? active)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is int index && index >= 0 && index <= 7)
            {
                ApplyEffort(active, index);
            }
        }

        private void ApplyEffort(EndpointConfig? active, int index)
        {
            if (active == null)
            {
                _Shell.WriteNotice(Loc.T("tui.model.noActiveEndpointEffort"));
                return;
            }

            ReasoningLevelEnum? level = TuiPresentation.LevelForEffortIndex(index);
            ReasoningEffortConfig? effort = null;
            if (level.HasValue)
            {
                effort = active.ReasoningEffort?.Clone() ?? new ReasoningEffortConfig();
                effort.Level = level;
            }

            try
            {
                active = Stored(TuiEndpointController.Mutations().SetEffort(active.Id ?? string.Empty, effort), active);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.saveFailed", ex.Message));
                return;
            }

            // Rebuild the running client so the next turn uses the new effort.
            _Context.OnEndpointSelected?.Invoke(active);
            _Controllers.Endpoints.Active.NoteApplied(active);
            lock (_Shell.Sync)
            {
                _Context.EffortLabel = TuiPresentation.EffortLabelFor(active);
            }

            _Shell.WriteNotice(Loc.T("tui.model.effortSet", TuiPresentation.EffortDisplayName(level)));
            _Shell.RefreshSidebar();
        }

        private async Task ResolveSettingsModalAsync(SettingsFormModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is not MuxSettings updated)
            {
                return;
            }

            try
            {
                SettingsLoader.SaveSettings(updated);
                bool cloudEnabled = updated.Cloud.Enabled;
                updated.Cloud.Enabled = SettingsLoader.UpdateCloud(c => c.Enabled = cloudEnabled).Enabled;
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.saveFailed", ex.Message));
                return;
            }

            // Apply the run-affecting values to the live template so the next turn uses them.
            _Context.OnSettingsChanged?.Invoke(updated);

            // Reflect the boundary-line choice immediately: it drives the layout, which is owned here rather
            // than by the agent-loop template. This mirrors ToggleBoundaries so /settings and /borders agree.
            lock (_Shell.Sync)
            {
                if (_Context.ShowBoundaries != updated.ShowBoundaryLines)
                {
                    _Context.ShowBoundaries = updated.ShowBoundaryLines;
                    _Shell.RebuildLayoutNoLock();
                }
            }

            _Shell.WriteNotice(Loc.T("tui.model.settingsSaved"));
            _Controllers.Completion.RefreshFooter();
            _Shell.RefreshSidebar();
        }

        private async Task ResolvePromptEditorAsync(PromptEditorModal modal, List<PromptProfile> stored)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is not List<PromptProfile> edited || edited.Count == 0)
            {
                return;
            }

            // Store a field that still matches its built-in default as empty, so it keeps inheriting.
            PromptProfile? active = null;
            foreach (PromptProfile p in edited)
            {
                if (p.SystemPrompt == Defaults.SystemPrompt) p.SystemPrompt = string.Empty;
                if (p.ToolsDisabledPrompt == Defaults.ToolsDisabledSystemPrompt) p.ToolsDisabledPrompt = string.Empty;
                if (p.CompactionPrompt == Defaults.CompactionSystemPrompt) p.CompactionPrompt = string.Empty;

                if (p.IsActive && active == null)
                {
                    active = p;
                }
            }

            if (active == null)
            {
                active = edited[0];
                active.IsActive = true;
            }

            PromptProfile? saved = SavePromptEdits(stored, edited);
            if (saved != null) _Shell.WriteNotice(Loc.T("tui.model.promptProfileApplied", saved.Name));
        }

        private static ConfigRecordEditor<PromptsFile, PromptProfile> PromptEditor()
        {
            return new ConfigRecordEditor<PromptsFile, PromptProfile>(new PromptProfileMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Local));
        }

        // The endpoint a mutation saved, by the id it changed, or the fallback when it is not in the result.
        private static EndpointConfig Stored(EndpointChangeSet changes, EndpointConfig fallback)
        {
            return changes.Endpoints.Find(e => string.Equals(e.Id, fallback.Id, StringComparison.Ordinal)) ?? fallback;
        }

        #endregion
    }
}
