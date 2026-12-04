namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;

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
            string[] names = { "Off", "None", "Minimal", "Low", "Medium", "High", "Extra high", "Max" };
            List<string> labels = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                string marker = i == selected ? "● " : "  ";
                labels.Add(marker + names[i]);
            }

            EffortSelectModal modal = new EffortSelectModal("Reasoning effort: ↑↓ then Enter to apply", labels, selected);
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
                _Shell.WriteNotice("Unable to load settings: " + ex.Message);
                return;
            }

            SettingsFormModal modal = new SettingsFormModal("Settings", settings);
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
            lock (_Shell.Sync)
            {
                name = _Context.EndpointName;
            }

            foreach (EndpointConfig endpoint in TuiEndpointController.LoadEndpointsSafe())
            {
                if (string.Equals(endpoint.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return endpoint;
                }
            }

            return null;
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
                _Shell.WriteNotice("No active endpoint to toggle thinking on");
                return;
            }

            active.ShowThinking = !active.ShowThinking;

            try
            {
                List<EndpointConfig> endpoints = TuiEndpointController.LoadEndpointsSafe();
                endpoints.RemoveAll(e => string.Equals(e.Name, active.Name, StringComparison.OrdinalIgnoreCase));
                endpoints.Add(active);
                SettingsLoader.SaveEndpoints(endpoints);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Save failed: " + ex.Message);
                return;
            }

            _Context.OnEndpointSelected?.Invoke(active);
            lock (_Shell.Sync)
            {
                _Context.ThinkingLabel = active.ShowThinking ? "on" : "off";
            }

            _Shell.WriteNotice($"Thinking display {(active.ShowThinking ? "on" : "off")} for endpoint {active.Name}");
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
                        return endpoint.ShowThinking ? "on" : "off";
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
                stored = new List<PromptProfile> { new PromptProfile { Name = "Default", IsActive = true } };
            }

            List<PromptProfile> display = new List<PromptProfile>();
            foreach (PromptProfile p in stored)
            {
                display.Add(new PromptProfile
                {
                    Name = p.Name,
                    IsActive = p.IsActive,
                    SystemPrompt = string.IsNullOrWhiteSpace(p.SystemPrompt) ? Defaults.SystemPrompt : p.SystemPrompt,
                    ToolsDisabledPrompt = string.IsNullOrWhiteSpace(p.ToolsDisabledPrompt) ? Defaults.ToolsDisabledSystemPrompt : p.ToolsDisabledPrompt,
                    CompactionPrompt = string.IsNullOrWhiteSpace(p.CompactionPrompt) ? Defaults.CompactionSystemPrompt : p.CompactionPrompt
                });
            }

            PromptEditorModal modal = new PromptEditorModal(display);
            _Shell.App.Modals.Push(modal);
            _ = ResolvePromptEditorAsync(modal);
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
                _Shell.WriteNotice("No active endpoint to set reasoning effort on");
                return;
            }

            ReasoningLevelEnum? level = TuiPresentation.LevelForEffortIndex(index);
            if (level.HasValue)
            {
                ReasoningEffortConfig config = active.ReasoningEffort?.Clone() ?? new ReasoningEffortConfig();
                config.Level = level;
                active.ReasoningEffort = config;
            }
            else
            {
                active.ReasoningEffort = null;
            }

            try
            {
                List<EndpointConfig> endpoints = TuiEndpointController.LoadEndpointsSafe();
                endpoints.RemoveAll(e => string.Equals(e.Name, active.Name, StringComparison.OrdinalIgnoreCase));
                endpoints.Add(active);
                SettingsLoader.SaveEndpoints(endpoints);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice("Save failed: " + ex.Message);
                return;
            }

            // Rebuild the running client so the next turn uses the new effort.
            _Context.OnEndpointSelected?.Invoke(active);
            lock (_Shell.Sync)
            {
                _Context.EffortLabel = TuiPresentation.EffortLabelFor(active);
            }

            _Shell.WriteNotice($"Reasoning effort set to {TuiPresentation.EffortDisplayName(level)}");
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
                _Shell.WriteNotice("Save failed: " + ex.Message);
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

            _Shell.WriteNotice("Settings saved. Some changes apply on the next turn; concurrency and startup-only options apply on next launch.");
            _Controllers.Completion.RefreshFooter();
            _Shell.RefreshSidebar();
        }

        private async Task ResolvePromptEditorAsync(PromptEditorModal modal)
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

            SettingsLoader.SavePrompts(edited);
            _Context.OnPromptProfileSelected?.Invoke(active);
            _Shell.WriteNotice($"Prompt profile: {active.Name}");
        }

        #endregion
    }
}
