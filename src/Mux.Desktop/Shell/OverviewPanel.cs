namespace Mux.Desktop.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Utility;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;
    using Mux.Desktop.Views;

    /// <summary>
    /// The empty-state overview: a configuration snapshot (endpoints, default model, MCP servers, skills,
    /// telemetry) and the most recent conversations.
    /// </summary>
    internal sealed class OverviewPanel
    {
        private readonly MainWindow _Shell;

        /// <summary>
        /// Instantiate the collaborator for a shell window.
        /// </summary>
        /// <param name="shell">The owning main window. Required.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal OverviewPanel(MainWindow shell)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        }

        internal async Task PopulateOverviewAsync()
        {
            if (_Shell.LayoutBuilder.OverviewHost == null)
            {
                return;
            }

            if (_Shell.LayoutBuilder.QuipText != null)
            {
                _Shell.LayoutBuilder.QuipText.Text = WelcomeQuips.Next();
            }

            _Shell.LayoutBuilder.OverviewHost.Children.Clear();

            // Configuration snapshot.
            try
            {
                List<EndpointConfig> endpoints = SettingsLoader.LoadEndpoints();
                MuxSettings settings = SettingsLoader.LoadSettings();
                int mcpCount = SettingsLoader.LoadMcpServers().Count;

                EndpointConfig? def = null;
                foreach (EndpointConfig endpoint in endpoints)
                {
                    if (endpoint.IsDefault)
                    {
                        def = endpoint;
                        break;
                    }
                }

                if (def == null && endpoints.Count > 0)
                {
                    def = endpoints[0];
                }

                WrapPanel stats = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                stats.Children.Add(StatPill(_Shell.L(StringKeys.NavEndpoints), endpoints.Count.ToString(), "Configured model endpoints. Manage under Manage ▸ Endpoints."));
                stats.Children.Add(StatPill(_Shell.L("main.statDefaultModel"), def != null ? (string.IsNullOrEmpty(def.Model) ? def.Name : def.Model) : _Shell.L("main.none"), "The endpoint new conversations use."));
                stats.Children.Add(StatPill(_Shell.L(StringKeys.NavMcp), mcpCount.ToString(), "Configured MCP tool servers."));
                stats.Children.Add(StatPill(_Shell.L(StringKeys.NavSkills), settings.SkillsEnabled ? _Shell.L("main.on") : _Shell.L("main.off"), "Whether user skills are loaded."));
                stats.Children.Add(StatPill(_Shell.L("main.statTelemetry"), settings.Telemetry.Enabled ? _Shell.L("main.on") : _Shell.L("main.off"), "Whether usage analytics are recorded."));
                _Shell.LayoutBuilder.OverviewHost.Children.Add(stats);
            }
            catch (Exception)
            {
                // Skip the config snapshot on any read failure.
            }

            // Recent conversations.
            try
            {
                IReadOnlyList<ThreadSummary> threads = await _Shell.ThreadService.ListAsync(CancellationToken.None);
                if (threads.Count > 0)
                {
                    StackPanel recent = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Stretch };
                    recent.Children.Add(new TextBlock { Text = _Shell.L("main.recentConversations"), FontWeight = FontWeight.SemiBold, Foreground = _Shell.ActiveTheme.Text, Margin = new Thickness(2, 6, 0, 2) });

                    int shown = 0;
                    foreach (ThreadSummary summary in threads)
                    {
                        if (shown >= 5)
                        {
                            break;
                        }

                        recent.Children.Add(RecentConversationRow(summary));
                        shown++;
                    }

                    _Shell.LayoutBuilder.OverviewHost.Children.Add(recent);
                }
            }
            catch (Exception)
            {
                // Skip recent conversations on failure.
            }
        }

        private Control StatPill(string label, string value, string tip)
        {
            StackPanel content = new StackPanel { Spacing = 1 };
            content.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), Foreground = _Shell.ActiveTheme.Muted, FontSize = 10, FontWeight = FontWeight.SemiBold });
            content.Children.Add(new TextBlock { Text = value, Foreground = _Shell.ActiveTheme.Text, FontSize = 15, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });

            return new Border
            {
                Background = _Shell.ActiveTheme.SurfaceAlt,
                BorderBrush = _Shell.ActiveTheme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 8, 8),
                MinWidth = 120,
                Child = content
            }.Tip(tip);
        }

        private Control RecentConversationRow(ThreadSummary summary)
        {
            Button button = new Button
            {
                Content = new TextBlock { Text = _Shell.DisplayTitle(summary), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = _Shell.ActiveTheme.Muted, FontSize = 13 },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 4, 8, 4)
            };
            button.Tip(_Shell.L("main.openConversation.tip"));
            button.Click += (sender, args) => _ = _Shell.TabsController.OpenThreadAsync(summary.Id);
            return button;
        }
    }
}
