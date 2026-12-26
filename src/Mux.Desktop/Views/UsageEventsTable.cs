namespace Mux.Desktop.Views
{
    using System;
    using System.Collections.Generic;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Layout;
    using Avalonia.Media;
    using Mux.Core.Telemetry;
    using Mux.Desktop.I18n;
    using Mux.Desktop.Services;

    /// <summary>
    /// The sortable per-call table of the usage window: a clickable header and one line per call.
    /// </summary>
    internal sealed class UsageEventsTable
    {
        private const string TableColumns = "150,1.2*,1.6*,66,66,86,86,72";

        private readonly List<UsageEventRow> _Events = new List<UsageEventRow>();
        private readonly IReadOnlyDictionary<string, string> _Conversations;
        private readonly Func<string?, string?>? _ConversationName;
        private int _SortColumn;
        private bool _SortDescending = true;

        /// <summary>Instantiate the table, sorted by time with the newest call first.</summary>
        /// <param name="conversations">The known conversations (session id to title). Required.</param>
        /// <param name="conversationName">Optional map from a session id to a conversation title.</param>
        /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
        internal UsageEventsTable(IReadOnlyDictionary<string, string> conversations, Func<string?, string?>? conversationName)
        {
            _Conversations = conversations ?? throw new ArgumentNullException(nameof(conversations));
            _ConversationName = conversationName;
        }

        /// <summary>The header row.</summary>
        internal Grid Header { get; } = new Grid { ColumnDefinitions = new ColumnDefinitions(TableColumns), Margin = new Thickness(2, 8, 2, 4) };

        /// <summary>The call rows.</summary>
        internal StackPanel Rows { get; } = new StackPanel { Spacing = 0 };

        /// <summary>How many calls are loaded.</summary>
        internal int Count
        {
            get => _Events.Count;
        }

        /// <summary>Rebuilds the header with the current sort marker.</summary>
        /// <param name="theme">The active theme.</param>
        internal void BuildHeader(AppTheme theme)
        {
            Header.Children.Clear();
            string[] headers = Headers();
            string[] headerTips = HeaderTips();
            for (int i = 0; i < headers.Length; i++)
            {
                int column = i;
                string caption = headers[i];
                if (i == _SortColumn)
                {
                    caption += _SortDescending ? "  ▼" : "  ▲";
                }

                Button cell = new Button
                {
                    Content = new TextBlock { Text = caption, Foreground = theme.Muted, FontSize = 12, FontWeight = FontWeight.SemiBold },
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(4, 2, 4, 2),
                    HorizontalContentAlignment = HorizontalAlignment.Left
                };
                cell.Tip((i < headerTips.Length ? headerTips[i] : headers[i]) + " " + Localizer.T("usage.sortHint"));
                cell.Click += (sender, args) => SortBy(column, theme);
                Grid.SetColumn(cell, i);
                Header.Children.Add(cell);
            }
        }

        /// <summary>Replaces the calls.</summary>
        /// <param name="rows">The calls.</param>
        /// <param name="theme">The active theme.</param>
        internal void Show(IEnumerable<UsageEventRow> rows, AppTheme theme)
        {
            _Events.Clear();
            _Events.AddRange(rows);
            RenderEvents(theme);
        }

        /// <summary>Removes every call.</summary>
        internal void Clear()
        {
            Rows.Children.Clear();
            _Events.Clear();
        }

        // Resolved per render (not cached) so a live locale change is reflected on the next open.
        private static string[] Headers()
        {
            return new[]
            {
                Localizer.T("usage.col.when"),
                Localizer.T("usage.col.endpoint"),
                Localizer.T("usage.col.conversation"),
                Localizer.T("usage.col.in"),
                Localizer.T("usage.col.out"),
                Localizer.T("usage.col.latency"),
                Localizer.T("usage.col.cost"),
                Localizer.T("usage.col.status")
            };
        }

        private static string[] HeaderTips()
        {
            return new[]
            {
                Localizer.T("usage.col.when.tip"),
                Localizer.T("usage.col.endpoint.tip"),
                Localizer.T("usage.col.conversation.tip"),
                Localizer.T("usage.col.in.tip"),
                Localizer.T("usage.col.out.tip"),
                Localizer.T("usage.col.latency.tip"),
                Localizer.T("usage.col.cost.tip"),
                Localizer.T("usage.col.status.tip")
            };
        }

        private void SortBy(int column, AppTheme theme)
        {
            if (column == _SortColumn)
            {
                _SortDescending = !_SortDescending;
            }
            else
            {
                _SortColumn = column;
                _SortDescending = true;
            }

            BuildHeader(theme);
            RenderEvents(theme);
        }

        private void RenderEvents(AppTheme theme)
        {
            SortEvents();
            Rows.Children.Clear();

            foreach (UsageEventRow row in _Events)
            {
                Grid line = new Grid { Margin = new Thickness(2, 3, 2, 3), ColumnDefinitions = new ColumnDefinitions(TableColumns) };
                AddDataCell(line, 0, DateTimeOffset.FromUnixTimeMilliseconds(row.TimestampUnixMs).LocalDateTime.ToString("MMM d HH:mm:ss"), theme);
                AddDataCell(line, 1, row.EndpointName, theme);
                AddDataCell(line, 2, ConversationLabel(row), theme);
                AddDataCell(line, 3, row.InputTokens.ToString("#,##0"), theme);
                AddDataCell(line, 4, row.OutputTokens.ToString("#,##0"), theme);
                AddDataCell(line, 5, row.TotalMs.HasValue ? row.TotalMs.Value.ToString("#,##0") + " ms" : "\u2014", theme);
                AddDataCell(line, 6, "$" + row.CostUsd.ToString("0.0000"), theme);

                TextBlock status = new TextBlock
                {
                    Text = row.Success ? Localizer.T("usage.status.ok") : (string.IsNullOrEmpty(row.ErrorCode) ? Localizer.T("usage.status.error") : row.ErrorCode),
                    Foreground = row.Success ? theme.Success : theme.Error,
                    FontSize = 12,
                    Margin = new Thickness(4, 2, 4, 2)
                };
                status.Tip(row.Success ? Localizer.T("usage.status.ok.tip") : Localizer.T("usage.status.failed.tip") + (string.IsNullOrEmpty(row.ErrorCode) ? "." : ": " + row.ErrorCode));
                Grid.SetColumn(status, 7);
                line.Children.Add(status);

                if (!string.IsNullOrEmpty(row.AppliedReasoningEffort))
                {
                    line.Tip(Localizer.T("usage.effortSent") + ": " + row.AppliedReasoningEffort);
                }

                Rows.Children.Add(line);
            }
        }

        private void SortEvents()
        {
            _Events.Sort((a, b) => CompareByColumn(a, b, _SortColumn));
            if (_SortDescending)
            {
                _Events.Reverse();
            }
        }

        private int CompareByColumn(UsageEventRow a, UsageEventRow b, int column)
        {
            switch (column)
            {
                case 0:
                    return a.TimestampUnixMs.CompareTo(b.TimestampUnixMs);
                case 1:
                    return string.Compare(a.EndpointName, b.EndpointName, StringComparison.OrdinalIgnoreCase);
                case 2:
                    return string.Compare(ConversationLabel(a), ConversationLabel(b), StringComparison.OrdinalIgnoreCase);
                case 3:
                    return a.InputTokens.CompareTo(b.InputTokens);
                case 4:
                    return a.OutputTokens.CompareTo(b.OutputTokens);
                case 5:
                    return (a.TotalMs ?? 0).CompareTo(b.TotalMs ?? 0);
                case 6:
                    return a.CostUsd.CompareTo(b.CostUsd);
                case 7:
                    return a.Success.CompareTo(b.Success);
                default:
                    return 0;
            }
        }

        private string ConversationLabel(UsageEventRow row)
        {
            string? resolved = _ConversationName?.Invoke(row.SessionId);
            if (string.IsNullOrWhiteSpace(resolved) && row.SessionId != null && _Conversations.TryGetValue(row.SessionId, out string? known))
            {
                resolved = known;
            }

            return UsageScope.ConversationLabel(row.SessionId, resolved);
        }

        private static void AddDataCell(Grid grid, int column, string text, AppTheme theme)
        {
            TextBlock cell = new TextBlock
            {
                Text = text,
                Foreground = theme.Text,
                FontSize = 12,
                Margin = new Thickness(4, 2, 4, 2),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            if (!string.IsNullOrEmpty(text))
            {
                cell.Tip(text);
            }

            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }
    }
}
