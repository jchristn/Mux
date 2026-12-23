namespace Mux.Cli.App
{
    using System;
    using Mux.Core.Approvals;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Modals;

    /// <summary>
    /// An approval prompt whose countdown advances only while it is visible and topmost. Its choices, by index:
    /// 0 approve once, 1 deny, 2 always allow this session, 3 always allow the tool (saved as a rule), and, when a
    /// pattern is suggested, 4 always allow the pattern (saved as a rule).
    /// </summary>
    internal sealed class ToolApprovalModal : Modal
    {
        private readonly string _Name;
        private readonly int _Seconds;
        private readonly ApprovalCountdown _Countdown;
        private readonly string? _Pattern;
        private int _Selected;
        internal ToolApprovalModal(string name, int seconds, TimeProvider? clock = null, string? suggestedPattern = null)
        {
            _Name = name;
            _Seconds = seconds;
            _Countdown = new ApprovalCountdown(seconds, clock);
            _Pattern = string.IsNullOrWhiteSpace(suggestedPattern) ? null : suggestedPattern;
        }

        /// <summary>The number of choices: four, or five when a pattern is suggested.</summary>
        internal int OptionCount => _Pattern == null ? 4 : 5;

        /// <summary>The answer string for a closing index, as <see cref="ApprovalResponseParser"/> reads it.</summary>
        internal string ResponseFor(int index)
        {
            if (index == 0) return ApprovalResponseParser.Approve;
            if (index == 2) return ApprovalResponseParser.AlwaysSession;
            if (index == 3) return ApprovalResponseParser.AlwaysTool;
            if (index == 4 && _Pattern != null) return ApprovalResponseParser.ForPattern(_Pattern);
            return ApprovalResponseParser.Deny;
        }
        public override bool HandleKey(KeyEvent key)
        {
            if (key.Code == KeyCode.Escape) RequestClose(-1);
            else if (key.Code == KeyCode.Enter) RequestClose(_Selected);
            else if (key.Code == KeyCode.Up) _Selected = Math.Max(0, _Selected - 1);
            else if (key.Code == KeyCode.Down) _Selected = Math.Min(OptionCount - 1, _Selected + 1);
            return true;
        }
        public override void Render(ISurface surface)
        {
            if (IsClosed) return;
            int width = Math.Min(64, surface.Size.Width);
            int height = Math.Min(7 + OptionCount, surface.Size.Height);
            bool visible = IsTopmost && width >= 30 && height >= 7 + OptionCount;
            if (_Countdown.Update(visible)) { RequestClose(0); return; }
            int x = (surface.Size.Width - width) / 2;
            int y = (surface.Size.Height - height) / 2;
            Rect box = new Rect(x, y, width, height);
            surface.Fill(box, Cell.Blank(CellStyle.Default));
            surface.DrawBox(box, CellStyle.Default, Loc.T("tui.approval.title", _Name));
            string[] options = _Pattern == null
                ? new[] { Loc.T("tui.approval.approveOnce"), Loc.T("tui.approval.deny"), Loc.T("tui.approval.alwaysAllow"), Loc.T("tui.approval.alwaysTool") }
                : new[] { Loc.T("tui.approval.approveOnce"), Loc.T("tui.approval.deny"), Loc.T("tui.approval.alwaysAllow"), Loc.T("tui.approval.alwaysTool"), Loc.T("tui.approval.alwaysPattern", Fit(_Pattern, width - 30)) };
            for (int i = 0; i < options.Length; i++)
                surface.DrawText(x + 2, y + 2 + i, (i == _Selected ? "> " : "  ") + options[i], CellStyle.Default);
            surface.DrawText(x + 2, y + 3 + options.Length, _Seconds > 0 ? Loc.Plural("tui.approval.autoApproveIn", _Countdown.RemainingSeconds) : Loc.T("tui.approval.autoApproveDisabled"), CellStyle.Default);
            surface.DrawText(x + 2, y + 4 + options.Length, Loc.T("tui.approval.hint"), CellStyle.Default);
        }

        private static string Fit(string text, int max)
        {
            int limit = Math.Max(8, max);
            return text.Length <= limit ? text : text.Substring(0, limit - 3) + "...";
        }
    }
}
