namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Utility;
    using Mux.Localization;
    using TUIKit.Modals;

    /// <summary>
    /// Endpoint management for the interactive shell: the endpoint picker, switching and model warm-up,
    /// adding, editing and removing endpoints, and importing models. Every change is one
    /// <see cref="EndpointMutations"/> operation against <c>endpoints.json</c> as it is now, so endpoints changed
    /// elsewhere are never overwritten, and <see cref="Active"/> follows changes made elsewhere.
    /// </summary>
    internal sealed class TuiEndpointController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiEndpointController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators, for calls between them. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiEndpointController(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
            Active = new TuiActiveEndpoint(shell, context, controllers);
        }

        #endregion

        #region Internal-Members

        /// <summary>The stored endpoint the session runs on, and how it follows changes made elsewhere.</summary>
        internal TuiActiveEndpoint Active { get; }

        /// <summary>
        /// Opens the endpoint picker with its management actions.
        /// </summary>
        internal void OpenEndpointModal()
        {
            List<EndpointConfig> endpoints = LoadEndpointsSafe();
            List<string> options = new List<string>();
            List<EndpointMenuAction> actions = new List<EndpointMenuAction>();

            foreach (EndpointConfig endpoint in endpoints)
            {
                string marker = string.Equals(endpoint.Name, _Context.EndpointName, StringComparison.OrdinalIgnoreCase) ? "● " : "  ";
                options.Add($"{marker}{endpoint.Name}  ({endpoint.AdapterType} · {endpoint.Model})");
                actions.Add(EndpointMenuAction.Switch);
            }

            // A blank separator row sets the configured models apart from the management actions below.
            if (endpoints.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(EndpointMenuAction.None);
            }

            options.Add(Loc.T("tui.endpoints.menuAdd"));
            actions.Add(EndpointMenuAction.Add);
            if (endpoints.Count > 0)
            {
                options.Add(Loc.T("tui.endpoints.menuEdit"));
                actions.Add(EndpointMenuAction.Edit);
                options.Add(Loc.T("tui.endpoints.menuRemove"));
                actions.Add(EndpointMenuAction.Remove);
            }

            if (endpoints.Count > 0)
            {
                options.Add(Loc.T("tui.endpoints.menuImportModels"));
                actions.Add(EndpointMenuAction.ImportModels);
            }

            options.Add(Loc.T("tui.endpoints.menuImportOllama"));
            actions.Add(EndpointMenuAction.Import);

            EndpointSelectModal modal = new EndpointSelectModal(Loc.T("tui.endpoints.pickerTitle"), options, endpoints.Count);
            _Shell.App.Modals.Push(modal);
            _ = ResolveEndpointModalAsync(modal, endpoints, actions);
        }

        /// <summary>
        /// Makes an endpoint active for future turns and validates its model in the background.
        /// </summary>
        /// <param name="endpoint">The endpoint.</param>
        internal void SwitchEndpoint(EndpointConfig endpoint)
        {
            bool changed = !string.Equals(_Context.EndpointName, endpoint.Name, StringComparison.OrdinalIgnoreCase);
            lock (_Shell.Sync)
            {
                _Context.EndpointName = endpoint.Name;
                _Context.Model = endpoint.Model;
                _Context.EffortLabel = TuiPresentation.EffortLabelFor(endpoint);
                _Context.ThinkingLabel = endpoint.ShowThinking ? Loc.T("tui.model.thinkingOn") : Loc.T("tui.model.thinkingOff");
            }

            // Record the switch before telling listeners, so a listener (or a caller waiting on it) never sees the
            // previous endpoint as active.
            Active.NoteApplied(endpoint);
            _Context.OnEndpointSelected?.Invoke(endpoint);

            if (changed)
            {
                ConversationMessage notice = ConversationMessage.ModelSwitch(endpoint.Name, endpoint.Model);
                lock (_Shell.Sync) _Context.ConversationHistory.Add(notice);
                _Shell.WriteNotice(notice.Content!);
                _ = _Controllers.Session.SaveSessionAsync();
            }
            _Controllers.Completion.RefreshFooter();
            _Shell.RefreshSidebar();

            ValidateSwitchedModel(endpoint);
        }

        /// <summary>
        /// Warm the active endpoint's model once at startup, mirroring what an endpoint switch does. Resolves
        /// the active endpoint from config by name and defers to the shared validate/warm path.
        /// </summary>
        internal void WarmInitialModel()
        {
            if (_Context.OnValidateModel == null)
            {
                return;
            }

            EndpointConfig? active = _Controllers.ModelSettings.LoadActiveEndpoint();
            if (active != null)
            {
                ValidateSwitchedModel(active);
            }
        }

        /// <summary>
        /// The mutations service for the active configuration directory, resolved on each call so a directory
        /// override (tests) applies.
        /// </summary>
        /// <returns>The mutations service (origin <c>local</c>).</returns>
        internal static EndpointMutations Mutations()
        {
            return new EndpointMutations(new EndpointStore(SettingsLoader.GetConfigDirectory()), EndpointChangeOriginEnum.Local);
        }

        /// <summary>
        /// Adds a new endpoint. When it is flagged default the others are demoted. A name already in use is refused.
        /// </summary>
        /// <param name="endpoint">The endpoint from the form; not changed.</param>
        /// <returns>The endpoint as saved (with its id), or null when the save failed (a notice says why).</returns>
        internal EndpointConfig? AddEndpoint(EndpointConfig endpoint)
        {
            try
            {
                EndpointChangeSet changes = Mutations().Add(endpoint);
                _Shell.WriteNotice(Loc.T("tui.endpoints.saved", endpoint.Name));
                return changes.Endpoints.Find(e => changes.EndpointIds.Contains(e.Id ?? string.Empty)) ?? endpoint;
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.saveFailed", ex.Message));
                return null;
            }
        }

        /// <summary>
        /// Saves an edit made in the endpoint form: only the fields that differ between the endpoint as the form
        /// opened it and as the form saved it are written, so a field changed elsewhere meanwhile keeps its value.
        /// </summary>
        /// <param name="original">The endpoint as the form opened it (as loaded, with its id).</param>
        /// <param name="edited">The endpoint as the form saved it.</param>
        /// <returns>The endpoint as saved, or null when the save failed (a notice says why).</returns>
        internal EndpointConfig? EditEndpoint(EndpointConfig original, EndpointConfig edited)
        {
            try
            {
                EndpointMutations mutations = Mutations();
                string id = original.Id ?? mutations.Store.Load().Find(e => string.Equals(e.Name, original.Name, StringComparison.OrdinalIgnoreCase))?.Id ?? string.Empty;
                EndpointPatch patch = EndpointPatch.FromDifference(original, edited);
                List<EndpointConfig> saved = patch.Count == 0 ? mutations.Store.Load() : mutations.Patch(id, patch).Endpoints;
                _Shell.WriteNotice(Loc.T("tui.endpoints.updated", edited.Name));
                return saved.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal)) ?? edited;
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.saveFailed", ex.Message));
                return null;
            }
        }

        /// <summary>
        /// Removes one endpoint. Removing one already gone is not an error.
        /// </summary>
        /// <param name="endpoint">The endpoint, as loaded (with its id).</param>
        /// <returns>True when the endpoint is no longer stored.</returns>
        internal bool RemoveEndpoint(EndpointConfig endpoint)
        {
            try
            {
                Mutations().Delete(endpoint.Id ?? string.Empty);
                Active.NoteRemoved(endpoint);
                _Shell.WriteNotice(Loc.T("tui.endpoints.removed", endpoint.Name));
                return true;
            }
            catch (EndpointNotFoundException)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.alreadyRemoved", endpoint.Name));
                return true;
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.removeFailed", ex.Message));
                return false;
            }
        }

        /// <summary>
        /// Loads the configured endpoints, for display only: never save a list read here.
        /// </summary>
        /// <returns>The endpoints; empty when they cannot be loaded.</returns>
        internal static List<EndpointConfig> LoadEndpointsSafe()
        {
            try
            {
                return SettingsLoader.LoadEndpoints();
            }
            catch (Exception)
            {
                return new List<EndpointConfig>();
            }
        }

        #endregion

        #region Private-Methods

        private async Task ResolveEndpointModalAsync(EndpointSelectModal modal, List<EndpointConfig> endpoints, List<EndpointMenuAction> actions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (!(result is EndpointModalResult choice))
            {
                return;
            }

            // The + shortcut opens the new-endpoint form whichever row is highlighted.
            if (choice.Activation == EndpointModalActivationEnum.Add)
            {
                await AddEndpointFormAsync().ConfigureAwait(false);
                return;
            }

            int index = choice.Index;
            if (index < 0 || index >= actions.Count)
            {
                return;
            }

            // The e/d/Delete shortcuts act on the highlighted endpoint directly, skipping the "which
            // endpoint?" picker the management rows use.
            if (choice.Activation == EndpointModalActivationEnum.Edit)
            {
                if (index < endpoints.Count)
                {
                    await EditEndpointAsync(endpoints[index]).ConfigureAwait(false);
                }

                return;
            }

            if (choice.Activation == EndpointModalActivationEnum.Remove)
            {
                if (index < endpoints.Count)
                {
                    await RemoveEndpointConfirmAsync(endpoints[index]).ConfigureAwait(false);
                }

                return;
            }

            if (choice.Activation == EndpointModalActivationEnum.Validate)
            {
                if (index < endpoints.Count)
                {
                    await ValidateEndpointAsync(endpoints[index]).ConfigureAwait(false);
                }

                return;
            }

            switch (actions[index])
            {
                case EndpointMenuAction.Switch:
                    SwitchEndpoint(endpoints[index]);
                    break;
                case EndpointMenuAction.Add:
                    await AddEndpointFormAsync().ConfigureAwait(false);
                    break;
                case EndpointMenuAction.Edit:
                    await EditEndpointFormAsync(endpoints).ConfigureAwait(false);
                    break;
                case EndpointMenuAction.Remove:
                    await RemoveEndpointAsync(endpoints).ConfigureAwait(false);
                    break;
                case EndpointMenuAction.Import:
                    await ImportFromOllamaAsync().ConfigureAwait(false);
                    break;
                case EndpointMenuAction.ImportModels:
                    await ImportModelsFromEndpointAsync(endpoints).ConfigureAwait(false);
                    break;
                case EndpointMenuAction.None:
                default:
                    break;
            }
        }

        // Probe the highlighted endpoint's model on demand (the 'v' shortcut in the endpoints list) and present
        // the outcome in a result window, success, a reachable-but-failed validation, or an unreachable error.
        private async Task ValidateEndpointAsync(EndpointConfig endpoint)
        {
            if (_Context.OnValidateModel == null)
            {
                _Shell.App.Modals.Push(new MuxBoxModal(Loc.T("tui.endpoints.validationTitle"), new List<string> { Loc.T("tui.endpoints.validationUnavailable") }));
                return;
            }

            string label = string.IsNullOrWhiteSpace(endpoint.Model) ? endpoint.Name : endpoint.Model;
            _Shell.WriteNotice(Loc.T("tui.endpoints.validating", endpoint.Name, label));

            ModelLoadResult result;
            try
            {
                result = await _Context.OnValidateModel(endpoint, _Shell.ShutdownToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                result = ModelLoadResult.Fail(ex.Message);
            }

            _Shell.App.Modals.Push(new MuxBoxModal(Loc.T("tui.endpoints.validateTitle", endpoint.Name), TuiPresentation.BuildValidationLines(endpoint, result)));
        }

        // After an endpoint switch, load/validate the newly selected model in the background, for lazily
        // loading backends (Ollama) this warms the model into memory; for hosted providers it confirms the
        // model, URL, and credentials are usable before the next turn. The outcome is surfaced as a notice.
        private void ValidateSwitchedModel(EndpointConfig endpoint)
        {
            if (_Context.OnValidateModel == null)
            {
                return;
            }

            string label = string.IsNullOrWhiteSpace(endpoint.Model) ? endpoint.Name : endpoint.Model;
            _Shell.WriteNotice(Loc.T("tui.endpoints.loadingModel", label, endpoint.Name));

            _ = Task.Run(async () =>
            {
                try
                {
                    ModelLoadResult result = await _Context.OnValidateModel(endpoint, _Shell.ShutdownToken).ConfigureAwait(false);
                    if (result.Success)
                    {
                        _Shell.PostNotice(Loc.T("tui.endpoints.modelLoaded", label, endpoint.Name));
                    }
                    else
                    {
                        _Shell.PostNotice(Loc.T("tui.endpoints.modelLoadFailed", label, endpoint.Name, result.Error));
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    _Shell.PostNotice(Loc.T("tui.endpoints.modelLoadFailed", label, endpoint.Name, ex.Message));
                }
            });
        }

        private async Task AddEndpointFormAsync()
        {
            EndpointFormModal modal = new EndpointFormModal(Loc.T("tui.endpoints.addTitle"));
            _Shell.App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is EndpointConfig endpoint)
            {
                // Make the newly added endpoint active so the very next turn uses its adapter, URL, and
                // model, otherwise a freshly added endpoint looks ignored until it is switched to.
                EndpointConfig? saved = AddEndpoint(endpoint);
                if (saved != null) SwitchEndpoint(saved);
            }
        }

        private async Task EditEndpointFormAsync(List<EndpointConfig> endpoints)
        {
            List<string> names = new List<string>();
            foreach (EndpointConfig endpoint in endpoints)
            {
                names.Add(endpoint.Name);
            }

            WideSelectModal pick = WideSelectModal.Fit(Loc.T("tui.endpoints.editWhich"), names);
            _Shell.App.Modals.Push(pick);
            object? pickResult = await pick.Completion.ConfigureAwait(false);
            int pickIndex = pickResult is int p ? p : -1;
            if (pickIndex < 0 || pickIndex >= endpoints.Count)
            {
                return;
            }

            await EditEndpointAsync(endpoints[pickIndex]).ConfigureAwait(false);
        }

        private async Task EditEndpointAsync(EndpointConfig original)
        {
            EndpointFormModal modal = new EndpointFormModal(Loc.T("tui.endpoints.editTitle", original.Name), original);
            _Shell.App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is EndpointConfig form)
            {
                EndpointConfig? edited = EditEndpoint(original, form);
                if (edited == null) return;

                // Keep the running session consistent if the active endpoint was edited.
                bool editingActive;
                lock (_Shell.Sync)
                {
                    editingActive = string.Equals(original.Name, _Context.EndpointName, StringComparison.OrdinalIgnoreCase);
                }

                if (editingActive)
                {
                    SwitchEndpoint(edited);
                }
            }
        }

        private async Task RemoveEndpointAsync(List<EndpointConfig> endpoints)
        {
            List<string> names = new List<string>();
            foreach (EndpointConfig endpoint in endpoints)
            {
                names.Add(endpoint.Name);
            }

            WideSelectModal pick = WideSelectModal.Fit(Loc.T("tui.endpoints.removeWhich"), names);
            _Shell.App.Modals.Push(pick);
            object? pickResult = await pick.Completion.ConfigureAwait(false);
            int pickIndex = pickResult is int p ? p : -1;
            if (pickIndex < 0 || pickIndex >= endpoints.Count)
            {
                return;
            }

            await RemoveEndpointConfirmAsync(endpoints[pickIndex]).ConfigureAwait(false);
        }

        private async Task RemoveEndpointConfirmAsync(EndpointConfig endpoint)
        {
            string name = endpoint.Name;
            MessageModal confirm = new MessageModal(Loc.T("tui.endpoints.removeTitle"), Loc.T("tui.endpoints.removeConfirm", name), new List<string> { Loc.T("tui.endpoints.remove"), Loc.T("tui.endpoints.cancel") });
            _Shell.App.Modals.Push(confirm);
            object? confirmResult = await confirm.Completion.ConfigureAwait(false);
            if (!(confirmResult is int c) || c != 0)
            {
                return;
            }

            RemoveEndpoint(endpoint);
        }

        private async Task ImportFromOllamaAsync()
        {
            // Ask for the Ollama base URL to import completion models from.
            PromptModal urlPrompt = new PromptModal(Loc.T("tui.endpoints.ollamaUrlPrompt"), "http://127.0.0.1:11434");
            _Shell.App.Modals.Push(urlPrompt);
            object? urlResult = await urlPrompt.Completion.ConfigureAwait(false);
            string entered = (urlResult as string ?? string.Empty).Trim();
            if (entered.Length == 0)
            {
                return;
            }

            string normalized = OllamaModelLister.NormalizeBaseUrl(entered);

            // Pull the installed models from the endpoint.
            _Shell.WriteNotice(Loc.T("tui.endpoints.queryingOllama", normalized));
            List<string> models;
            try
            {
                models = await OllamaModelLister
                    .ListModelsAsync(normalized, LoadIgnoreCertSafe(), _Shell.ShutdownToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.ollamaImportFailed", ex.Message));
                return;
            }

            if (models.Count == 0)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.noModelsFound", normalized));
                return;
            }

            // Only offer model+endpoint combinations that are not already configured.
            List<EndpointConfig> existing = LoadEndpointsSafe();
            HashSet<string> alreadyImported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EndpointConfig endpoint in existing)
            {
                if (endpoint.AdapterType == AdapterTypeEnum.Ollama
                    && string.Equals(OllamaModelLister.NormalizeBaseUrl(endpoint.BaseUrl), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    alreadyImported.Add(endpoint.Model);
                }
            }

            List<string> candidates = new List<string>();
            foreach (string model in models)
            {
                if (!alreadyImported.Contains(model))
                {
                    candidates.Add(model);
                }
            }

            int skipped = models.Count - candidates.Count;
            if (candidates.Count == 0)
            {
                _Shell.WriteNotice(Loc.Plural("tui.endpoints.allAlreadyImported", models.Count, normalized));
                return;
            }

            string title = skipped > 0
                ? Loc.Plural("tui.endpoints.importFromSkipped", skipped, normalized)
                : Loc.T("tui.endpoints.importFrom", normalized);
            MultiSelectModal<string> picker = new MultiSelectModal<string>(title, candidates)
            {
                FooterHint = Loc.T("tui.endpoints.ollamaImportHint")
            };
            _Shell.App.Modals.Push(picker);
            object? pickResult = await picker.Completion.ConfigureAwait(false);
            if (!(pickResult is IReadOnlyList<int> chosen) || chosen.Count == 0)
            {
                return;
            }

            // Add an endpoint per selected model, skipping any combination that already exists and giving
            // each a name unique among the configured endpoints.
            List<EndpointConfig> current = LoadEndpointsSafe();
            List<EndpointConfig> created = new List<EndpointConfig>();
            HashSet<string> takenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EndpointConfig endpoint in current)
            {
                takenNames.Add(endpoint.Name);
            }

            int added = 0;
            foreach (int index in chosen)
            {
                if (index < 0 || index >= candidates.Count)
                {
                    continue;
                }

                string model = candidates[index];
                bool exists = current.Exists(e =>
                    e.AdapterType == AdapterTypeEnum.Ollama
                    && string.Equals(OllamaModelLister.NormalizeBaseUrl(e.BaseUrl), normalized, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(e.Model, model, StringComparison.OrdinalIgnoreCase));
                if (exists)
                {
                    continue;
                }

                string name = TuiPresentation.UniqueEndpointName(model, takenNames);
                takenNames.Add(name);
                created.Add(new EndpointConfig
                {
                    Name = name,
                    AdapterType = AdapterTypeEnum.Ollama,
                    BaseUrl = normalized,
                    Model = model
                });
                added++;
            }

            if (added == 0)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.nothingToImport"));
                return;
            }

            try
            {
                Mutations().Import(created);
                _Shell.WriteNotice(Loc.Plural("tui.endpoints.imported", added, normalized));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.importSaveFailed", ex.Message));
            }
        }

        // Asks a configured endpoint's backend which models its credentials can use (OpenAI, Anthropic, Gemini,
        // Bedrock, Azure OpenAI, xAI, Ollama, Ollama Cloud, OpenAI-compatible lists) and adds the chosen ones as
        // copies of that endpoint, keeping its adapter, URL, credentials, region, and project.
        private async Task ImportModelsFromEndpointAsync(List<EndpointConfig> endpoints)
        {
            if (endpoints.Count == 0)
            {
                return;
            }

            List<string> labels = endpoints.ConvertAll(e => $"{e.Name}  ({AdapterTypeEnumExtensions.ToKebab(e.AdapterType)} · {e.Model})");
            WideSelectModal sourcePicker = WideSelectModal.Fit(Loc.T("tui.endpoints.importWhich"), labels);
            _Shell.App.Modals.Push(sourcePicker);
            object? sourceResult = await sourcePicker.Completion.ConfigureAwait(false);
            if (!(sourceResult is int sourceIndex) || sourceIndex < 0 || sourceIndex >= endpoints.Count)
            {
                return;
            }

            EndpointConfig source = endpoints[sourceIndex];
            _Shell.WriteNotice(Loc.T("tui.endpoints.askingForModels", source.Name));
            EndpointModelListResult listing;
            try
            {
                listing = await EndpointModelLister.ListModelsAsync(source, LoadIgnoreCertSafe(), _Shell.ShutdownToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.modelListingFailed", ex.Message));
                return;
            }

            if (!listing.Success)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.modelListingRefused", source.Name, listing.ErrorMessage));
                return;
            }

            List<EndpointConfig> existing = LoadEndpointsSafe();
            List<string> candidates = listing.Models.FindAll(m => !EndpointModelImport.IsConfigured(source, m, existing));
            if (candidates.Count == 0)
            {
                _Shell.WriteNotice(Loc.Plural("tui.endpoints.allAlreadyConfigured", listing.Models.Count, source.Name));
                return;
            }

            MultiSelectModal<string> picker = new MultiSelectModal<string>(Loc.Plural("tui.endpoints.importFromNew", candidates.Count, source.Name), candidates)
            {
                FooterHint = Loc.T("tui.endpoints.importHint")
            };
            _Shell.App.Modals.Push(picker);
            object? pickResult = await picker.Completion.ConfigureAwait(false);
            if (!(pickResult is IReadOnlyList<int> chosen) || chosen.Count == 0)
            {
                return;
            }

            List<string> models = new List<string>();
            foreach (int index in chosen)
            {
                if (index >= 0 && index < candidates.Count) models.Add(candidates[index]);
            }

            try
            {
                EndpointMutations mutations = Mutations();
                List<EndpointConfig> created = EndpointModelImport.CreateEndpoints(source, models, mutations.Store.Load());
                mutations.Import(created);
                _Shell.WriteNotice(Loc.Plural("tui.endpoints.added", created.Count, source.Name));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.importSaveFailed", ex.Message));
            }
        }

        private static bool LoadIgnoreCertSafe()
        {
            try
            {
                return SettingsLoader.LoadSettings().IgnoreCertErrors;
            }
            catch (Exception)
            {
                return false;
            }
        }

        #endregion
    }
}
