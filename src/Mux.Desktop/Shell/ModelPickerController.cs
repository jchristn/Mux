namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia.Controls;
    using Avalonia.Media;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Desktop.Services;
    using Mux.Desktop.Views;

    /// <summary>
    /// The header model picker: populating it from the endpoint list, switching endpoints (from the picker, the
    /// Endpoints window, or <c>/endpoint</c>), validating the selected model, the reasoning-effort picker, and the
    /// context-usage indicator.
    /// </summary>
    internal sealed class ModelPickerController
    {
        private readonly MainWindow _Shell;
        private int _ModelValidationSeq;
        private bool _RefreshingModelPicker;

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal ModelPickerController(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal bool UseEndpoint(string name)
        {
            List<EndpointConfig> endpoints;
            try { endpoints = SettingsLoader.LoadEndpoints(); }
            catch (Exception exception) { _Shell.Renderer.AddNotice(exception.Message, isError: true); return false; }
            EndpointConfig? selected = EndpointSelection.FindByName(endpoints, name);
            if (selected == null)
            {
                _Shell.Renderer.AddNotice(string.Format(_Shell.L("main.endpointNotFound"), name), isError: true);
                return false;
            }
            // Use the same SelectionChanged path as the conversation's picker: runner, context, and validation.
            _Shell.LayoutBuilder.ModelPicker.ItemsSource = endpoints;
            _Shell.LayoutBuilder.ModelPicker.SelectedItem = selected;
            return true;
        }

        internal void SelectEndpointCommand(string argument)
        {
            List<EndpointConfig> endpoints;
            try { endpoints = SettingsLoader.LoadEndpoints(); }
            catch (Exception exception) { _Shell.Renderer.AddNotice(exception.Message, isError: true); return; }
            if (EndpointSelection.FindByName(endpoints, argument) != null) { UseEndpoint(argument); return; }
            string text = "/endpoint " + argument;
            if (EndpointSelection.CompleteCommand(text, text.Length, endpoints).Count > 0)
            {
                _Shell.LayoutBuilder.Composer.Text = text;
                _Shell.LayoutBuilder.Composer.CaretIndex = text.Length;
                _Shell.LayoutBuilder.Composer.Focus();
                _Shell.ComposerController.UpdateSlashCompletions();
            }
            else _Shell.Renderer.AddNotice(string.Format(_Shell.L("main.endpointNotFound"), argument), isError: true);
        }

        internal List<EndpointConfig> PickerEndpoints()
        {
            List<EndpointConfig> endpoints = new List<EndpointConfig>();
            if (_Shell.LayoutBuilder.ModelPicker?.ItemsSource != null)
                foreach (object? item in _Shell.LayoutBuilder.ModelPicker.ItemsSource)
                    if (item is EndpointConfig endpoint) endpoints.Add(endpoint);
            return endpoints;
        }

        internal async void OpenEffortPicker()
        {
            if (!(_Shell.LayoutBuilder.ModelPicker.SelectedItem is EndpointConfig selected))
            {
                _Shell.Renderer.AddNotice(_Shell.L("main.selectEndpointEffort"), isError: false);
                return;
            }

            List<EndpointConfig> endpoints = SettingsLoader.LoadEndpoints();
            EndpointConfig? target = endpoints.Find(e => string.Equals(e.Name, selected.Name, StringComparison.OrdinalIgnoreCase));
            if (target == null)
            {
                return;
            }

            if (await new ReasoningEffortDialog(target).ShowDialog<bool>(_Shell))
            {
                try
                {
                    new DesktopEndpointEditor(SettingsLoader.GetConfigDirectory()).SetEffort(target.Id, target.ReasoningEffort);
                }
                catch (Exception)
                {
                    // Best-effort.
                }

                PopulateModelPicker();
            }
        }

        // Reloads the endpoint list (after an endpoint is added, edited, or deleted) and keeps the endpoint in use
        // selected when it still exists; otherwise falls back to the default endpoint, then the first one. Tabs
        // pointing at an endpoint that no longer exists move to the selected one. The item template does not
        // recycle its text block, so the closed picker always shows the selected endpoint's name.
        internal void PopulateModelPicker()
        {
            _RefreshingModelPicker = true;
            try
            {
                List<EndpointConfig> endpoints = SettingsLoader.LoadEndpoints();
                string? currentName = _Shell.TabsController.Runner.EndpointName;
                EndpointConfig? preferred = EndpointSelection.Resolve(endpoints, currentName);

                _Shell.LayoutBuilder.ModelPicker.ItemsSource = endpoints;
                _Shell.LayoutBuilder.ModelPicker.SelectedItem = preferred;
                if (preferred == null)
                {
                    return;
                }

                _Shell.TabsController.Runner.EndpointName = preferred.Name;
                foreach (TabContext tab in _Shell.TabsController.Contexts.Values)
                {
                    string? tabEndpoint = tab.Runner.EndpointName;
                    if (!endpoints.Exists(e => string.Equals(e.Name, tabEndpoint, StringComparison.OrdinalIgnoreCase)))
                    {
                        tab.Runner.EndpointName = preferred.Name;
                    }
                }
            }
            catch (Exception)
            {
                // No endpoints configured; a send surfaces the error inline.
            }
            finally { _RefreshingModelPicker = false; }
        }

        internal async void OnModelSelected(object? sender, SelectionChangedEventArgs e)
        {
            if (_Shell.LayoutBuilder.ModelPicker.SelectedItem is EndpointConfig endpoint)
            {
                bool changed = !string.IsNullOrWhiteSpace(_Shell.TabsController.Runner.EndpointName)
                    && !string.Equals(_Shell.TabsController.Runner.EndpointName, endpoint.Name, StringComparison.OrdinalIgnoreCase);
                _Shell.TabsController.Runner.EndpointName = endpoint.Name;
                if (changed && !_RefreshingModelPicker)
                {
                    if (_Shell.TabsController.Ctx?.Conversation == null) await _Shell.NewChatAsync();
                    if (_Shell.TabsController.Ctx?.Conversation != null)
                    {
                        TabContext context = _Shell.TabsController.Ctx;
                        ConversationMessage notice = context.Conversation.RecordModelSwitch(endpoint.Name, endpoint.Model);
                        _Shell.Renderer.AddNotice(notice.Content!, isError: false);
                        await _Shell.PersistenceController.PersistCurrentAsync(context);
                    }
                }
                UpdateContextIndicator();
                _ = ValidateModelAsync(endpoint);
            }
        }

        private async Task ValidateModelAsync(EndpointConfig endpoint)
        {
            int seq = ++_ModelValidationSeq;
            _Shell.LayoutBuilder.ModelStatus.Foreground = _Shell.ActiveTheme.Muted;
            _Shell.LayoutBuilder.ModelStatus.Text = _Shell.L("main.modelChecking");

            bool ignoreCert = false;
            try
            {
                ignoreCert = SettingsLoader.LoadSettings().IgnoreCertErrors;
            }
            catch (Exception)
            {
                // Use the default on any settings read failure.
            }

            ModelLoadResult result;
            try
            {
                using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                result = await LlmClient.LoadModelAsync(endpoint, ignoreCert, cts.Token);
            }
            catch (Exception exception)
            {
                result = ModelLoadResult.Fail(exception.Message);
            }

            // Ignore a stale result if the user switched models again while this was in flight.
            if (seq != _ModelValidationSeq)
            {
                return;
            }

            if (result.Success)
            {
                _Shell.LayoutBuilder.ModelStatus.Foreground = _Shell.ActiveTheme.Success;
                _Shell.LayoutBuilder.ModelStatus.Text = "✓ " + _Shell.L("main.modelReady");
                _Shell.LayoutBuilder.ModelStatus.Tip(_Shell.L("main.modelStatus.ok.tip"));
            }
            else if (result.Reachable)
            {
                // The backend answered (so the URL, credentials, and model routing work), but the lightweight
                // validation request itself did not succeed. Normal chats may still work, so don't cry "unreachable".
                _Shell.LayoutBuilder.ModelStatus.Foreground = new SolidColorBrush(Color.Parse("#bf8700"));
                _Shell.LayoutBuilder.ModelStatus.Text = "⚠ " + _Shell.L("main.modelReachable");
                _Shell.LayoutBuilder.ModelStatus.Tip(string.Format(_Shell.L("main.modelStatus.reachable.tip"), result.Error ?? _Shell.L("main.unknownError")));
            }
            else
            {
                _Shell.LayoutBuilder.ModelStatus.Foreground = _Shell.ActiveTheme.Error;
                _Shell.LayoutBuilder.ModelStatus.Text = "✗ " + _Shell.L("main.modelUnreachable");
                _Shell.LayoutBuilder.ModelStatus.Tip(string.Format(_Shell.L("main.modelStatus.fail.tip"), result.Error ?? _Shell.L("main.unknownError")));
            }
        }

        // Point the shared model picker at the active tab's endpoint without changing it.
        internal void SyncModelPickerToActive()
        {
            string? endpointName = _Shell.TabsController.Active?.Runner.EndpointName;
            if (endpointName == null || _Shell.LayoutBuilder.ModelPicker.ItemsSource == null)
            {
                return;
            }

            foreach (object? item in _Shell.LayoutBuilder.ModelPicker.ItemsSource)
            {
                if (item is EndpointConfig config && string.Equals(config.Name, endpointName, StringComparison.Ordinal))
                {
                    if (!ReferenceEquals(_Shell.LayoutBuilder.ModelPicker.SelectedItem, config))
                    {
                        _Shell.LayoutBuilder.ModelPicker.SelectedItem = config;
                    }

                    return;
                }
            }
        }

        internal int SelectedContextWindow()
        {
            // ModelPicker is assigned partway through BuildHeader, but UpdateContextIndicator() runs earlier
            // in the same pass, so guard against the picker not existing yet (and having no selection).
            return _Shell.LayoutBuilder.ModelPicker?.SelectedItem is EndpointConfig endpoint ? endpoint.ContextWindow : 0;
        }

        internal void UpdateContextIndicator()
        {
            if (_Shell.LayoutBuilder.ContextIndicator == null || !_Shell.TabsController.RenderingActive)
            {
                return;
            }

            int window = SelectedContextWindow();
            if (_Shell.TabsController.LastEstimatedTokens <= 0 || window <= 0)
            {
                _Shell.LayoutBuilder.ContextIndicator.Text = string.Empty;
                return;
            }

            double fraction = Math.Min(1.0, (double)_Shell.TabsController.LastEstimatedTokens / window);
            _Shell.LayoutBuilder.ContextIndicator.Text = "ctx " + (fraction * 100).ToString("0") + "%";
            _Shell.LayoutBuilder.ContextIndicator.Foreground = fraction >= 0.9 ? _Shell.ActiveTheme.Error : fraction >= 0.75 ? new SolidColorBrush(Color.Parse("#bf8700")) : _Shell.ActiveTheme.Muted;
            _Shell.LayoutBuilder.ContextIndicator.Tip(string.Format(_Shell.L("main.ctx.tip"), _Shell.TabsController.LastEstimatedTokens.ToString("N0"), window.ToString("N0"), (fraction * 100).ToString("0")));
        }

        internal string? SelectedEndpointName()
        {
            return _Shell.LayoutBuilder.ModelPicker.SelectedItem is EndpointConfig endpoint ? endpoint.Name : null;
        }

        internal string? SelectedModel()
        {
            return _Shell.LayoutBuilder.ModelPicker.SelectedItem is EndpointConfig endpoint ? endpoint.Model : null;
        }
    }
}
