namespace Mux.Cli.App
{
    using System;
    using System.Globalization;
    using Mux.Core.Models;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Modals;
    using TUIKit.Widgets;

    /// <summary>
    /// A single modal form for editing the global <see cref="MuxSettings"/>. It hosts a <see cref="Form"/>
    /// with fields for every scalar/boolean setting — the agent-loop run limits (max iterations, optional
    /// token budget, concurrency), approval/queue defaults, tool and process timeouts, context and
    /// compaction tuning, the skills and task-planning toggles, and the network/UI flags. Navigate with
    /// Tab/↑↓; Enter validates and returns the mutated <see cref="MuxSettings"/> (via
    /// <see cref="Modal.Completion"/>); Escape cancels (returns null and leaves the settings untouched).
    /// Nested settings the caller manages elsewhere — <see cref="MuxSettings.ExternalSearch"/> and
    /// <see cref="MuxSettings.SystemPromptPath"/> — are not surfaced here and are carried over unchanged
    /// because the same instance is edited in place. Per-model overrides (for example an endpoint's own
    /// max-agent-iterations) live in the endpoint editor, not here.
    /// </summary>
    public sealed class SettingsFormModal : Modal
    {
        #region Private-Members

        private const int PadX = 3;
        private const int PadY = 1;

        // Wide enough to hold the longest field label ("Context window safety margin (%)") and the footer
        // hint without truncation on a normal-width terminal; it still shrinks to fit narrower screens.
        private const int ContentWidth = 64;

        private static readonly string[] _ApprovalPolicies = { "ask", "auto", "deny" };
        private static readonly string[] _EnqueueBehaviors = { "ask", "run_now", "queue_after", "add_to_focused" };
        private static readonly string[] _CompactionStrategies = { "summary", "trim" };
        private static readonly string[] _LargeFileModes = { "map", "summarize", "truncate" };


        private readonly string _Title;
        private readonly MuxSettings _Settings;
        private readonly Form _Form;
        private readonly ScrollingFormHost _Host;
        private readonly TextField _MaxAgentIterations;
        private readonly TextField _MaxTokenBudget;
        private readonly TextField _VerifyCommand;
        private readonly TextField _VerifyMaxAttempts;
        private readonly TextField _MaxConcurrency;
        private readonly RadioGroup _ApprovalPolicy;
        private readonly TextField _ToolAutoApproveSeconds;
        private readonly RadioGroup _EnqueueBehavior;
        private readonly TextField _ToolTimeout;
        private readonly TextField _ProcessTimeout;
        private readonly TextField _ContextSafetyMargin;
        private readonly TextField _TokenEstimationRatio;
        private readonly Checkbox _AutoCompact;
        private readonly TextField _ContextWarningThreshold;
        private readonly RadioGroup _CompactionStrategy;
        private readonly TextField _CompactionPreserveTurns;
        private readonly Checkbox _SkillsEnabled;
        private readonly TextField _SkillRefreshInterval;
        private readonly TextField _SkillsDirectory;
        private readonly Checkbox _TaskPlanning;
        private readonly Checkbox _TaskParallelism;
        private readonly Checkbox _IgnoreCertErrors;
        private readonly Checkbox _ShowBoundaryLines;
        private readonly RadioGroup _LargeFileMode;
        private readonly TextField _InlineThresholdBytes;
        private readonly TextField _InlineContextWindowFraction;
        private readonly TextField _SummaryChunkLines;
        private readonly Checkbox _SummaryCacheEnabled;
        private readonly TextField _SummaryCacheRetentionDays;
        private readonly Checkbox _CloudEnabled;
        private readonly TextField _CloudServerUrl;
        private readonly TextField _CloudMachineName;
        private readonly Checkbox _CloudRemoteApproval;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="SettingsFormModal"/> class.
        /// </summary>
        /// <param name="title">The box title (for example "Settings").</param>
        /// <param name="settings">The settings instance to edit in place. Must not be null.</param>
        public SettingsFormModal(string title, MuxSettings settings)
        {
            _Title = title ?? Loc.T("tui.settings.title");
            _Settings = settings ?? throw new ArgumentNullException(nameof(settings));

            _MaxAgentIterations = new TextField { Value = _Settings.MaxAgentIterations.ToString(CultureInfo.InvariantCulture) };
            _MaxTokenBudget = new TextField
            {
                Value = _Settings.MaxTokenBudget.HasValue
                    ? _Settings.MaxTokenBudget.Value.ToString(CultureInfo.InvariantCulture)
                    : string.Empty
            };
            _MaxConcurrency = new TextField { Value = _Settings.MaxConcurrency.ToString(CultureInfo.InvariantCulture) };
            _VerifyCommand = new TextField { Value = _Settings.Verify.Command ?? string.Empty };
            _VerifyMaxAttempts = new TextField { Value = _Settings.Verify.MaxAttempts.ToString(CultureInfo.InvariantCulture) };
            _ToolAutoApproveSeconds = new TextField { Value = _Settings.ToolAutoApproveSeconds.ToString(CultureInfo.InvariantCulture) };
            _ApprovalPolicy = new RadioGroup(_ApprovalPolicies);
            SelectRadio(_ApprovalPolicy, _ApprovalPolicies, _Settings.DefaultApprovalPolicy);
            _EnqueueBehavior = new RadioGroup(_EnqueueBehaviors);
            SelectRadio(_EnqueueBehavior, _EnqueueBehaviors, _Settings.DefaultEnqueueBehavior);
            _ToolTimeout = new TextField { Value = _Settings.ToolTimeoutMs.ToString(CultureInfo.InvariantCulture) };
            _ProcessTimeout = new TextField { Value = _Settings.ProcessTimeoutMs.ToString(CultureInfo.InvariantCulture) };
            _ContextSafetyMargin = new TextField { Value = _Settings.ContextWindowSafetyMarginPercent.ToString(CultureInfo.InvariantCulture) };
            _TokenEstimationRatio = new TextField { Value = _Settings.TokenEstimationRatio.ToString(CultureInfo.InvariantCulture) };
            _AutoCompact = new Checkbox(Loc.T("tui.settings.autoCompactHistory"), _Settings.AutoCompactEnabled);
            _ContextWarningThreshold = new TextField { Value = _Settings.ContextWarningThresholdPercent.ToString(CultureInfo.InvariantCulture) };
            _CompactionStrategy = new RadioGroup(_CompactionStrategies);
            SelectRadio(_CompactionStrategy, _CompactionStrategies, _Settings.CompactionStrategy);
            _CompactionPreserveTurns = new TextField { Value = _Settings.CompactionPreserveTurns.ToString(CultureInfo.InvariantCulture) };
            _SkillsEnabled = new Checkbox(Loc.T("tui.settings.loadUserSkills"), _Settings.SkillsEnabled);
            _SkillRefreshInterval = new TextField { Value = _Settings.SkillRefreshIntervalSeconds.ToString(CultureInfo.InvariantCulture) };
            _SkillsDirectory = new TextField { Value = _Settings.SkillsDirectory ?? string.Empty };
            _TaskPlanning = new Checkbox(Loc.T("tui.settings.allowTaskPlanning"), _Settings.TaskPlanningEnabled);
            _TaskParallelism = new Checkbox(Loc.T("tui.settings.allowTaskParallelism"), _Settings.TaskParallelismEnabled);
            _IgnoreCertErrors = new Checkbox(Loc.T("tui.settings.ignoreTlsErrors"), _Settings.IgnoreCertErrors);
            _ShowBoundaryLines = new Checkbox(Loc.T("tui.settings.showBoundaryLines"), _Settings.ShowBoundaryLines);
            _LargeFileMode = new RadioGroup(_LargeFileModes);
            SelectRadio(_LargeFileMode, _LargeFileModes, _Settings.Context.LargeFileMode);
            _InlineThresholdBytes = new TextField { Value = _Settings.Context.InlineThresholdBytes.ToString(CultureInfo.InvariantCulture) };
            _InlineContextWindowFraction = new TextField { Value = _Settings.Context.InlineContextWindowFraction.ToString(CultureInfo.InvariantCulture) };
            _SummaryChunkLines = new TextField { Value = _Settings.Context.SummaryChunkLines.ToString(CultureInfo.InvariantCulture) };
            _SummaryCacheEnabled = new Checkbox(Loc.T("tui.settings.cacheSummaries"), _Settings.Context.SummaryCacheEnabled);
            _SummaryCacheRetentionDays = new TextField { Value = _Settings.Context.SummaryCacheRetentionDays.ToString(CultureInfo.InvariantCulture) };

            _CloudEnabled = new Checkbox(Loc.T("tui.settings.connectWhenSignedIn"), _Settings.Cloud.Enabled);
            // The caller saves the connect switch through SettingsLoader.UpdateCloud (SaveSettings preserves it).
            _CloudServerUrl = new TextField { Value = _Settings.Cloud.ServerUrl };
            _CloudMachineName = new TextField { Value = _Settings.Cloud.MachineName ?? string.Empty };
            _CloudRemoteApproval = new Checkbox(Loc.T("tui.settings.remoteUsersMayApprove"), _Settings.Cloud.AllowRemoteToolApproval);

            _Form = new Form();
            _Form.AddSection(Loc.T("tui.settings.sectionAgent"));
            _Form.Add(Loc.T("tui.settings.maxAgentIterations"), _MaxAgentIterations, () => ValidateInt(_MaxAgentIterations.Value, Loc.T("tui.settings.maxAgentIterations"), 1, 1024));
            _Form.Add(Loc.T("tui.settings.maxTokenBudget"), _MaxTokenBudget, () => ValidateOptionalInt(_MaxTokenBudget.Value, Loc.T("tui.settings.maxTokenBudgetName"), 1, int.MaxValue));
            _Form.Add(Loc.T("tui.settings.maxConcurrency"), _MaxConcurrency, () => ValidateInt(_MaxConcurrency.Value, Loc.T("tui.settings.maxConcurrency"), 1, 32));
            _Form.Add(Loc.T("tui.settings.defaultApprovalPolicy"), _ApprovalPolicy);
            _Form.Add(Loc.T("tui.settings.toolAutoApprove"), _ToolAutoApproveSeconds, () => ValidateInt(_ToolAutoApproveSeconds.Value, Loc.T("tui.settings.toolAutoApproveName"), 0, int.MaxValue));
            _Form.Add(Loc.T("tui.settings.defaultEnqueueBehavior"), _EnqueueBehavior);
            _Form.AddSection(Loc.T("tui.settings.sectionVerify"));
            _Form.Add(Loc.T("tui.settings.verifyCommand"), _VerifyCommand);
            _Form.Add(Loc.T("tui.settings.verifyMaxAttempts"), _VerifyMaxAttempts, () => ValidateInt(_VerifyMaxAttempts.Value, Loc.T("tui.settings.verifyMaxAttempts"), 0, VerifySettings.MaxAttemptsLimit));
            _Form.AddSection(Loc.T("tui.settings.sectionTools"));
            _Form.Add(Loc.T("tui.settings.toolTimeout"), _ToolTimeout, () => ValidateInt(_ToolTimeout.Value, Loc.T("tui.settings.toolTimeoutName"), 1000, 300000));
            _Form.Add(Loc.T("tui.settings.processTimeout"), _ProcessTimeout, () => ValidateInt(_ProcessTimeout.Value, Loc.T("tui.settings.processTimeoutName"), 1000, 3600000));
            _Form.AddSection(Loc.T("tui.settings.sectionContext"));
            _Form.Add(Loc.T("tui.settings.contextSafetyMargin"), _ContextSafetyMargin, () => ValidateInt(_ContextSafetyMargin.Value, Loc.T("tui.settings.contextSafetyMarginName"), 5, 50));
            _Form.Add(Loc.T("tui.settings.tokenEstimationRatio"), _TokenEstimationRatio, () => ValidateDouble(_TokenEstimationRatio.Value, Loc.T("tui.settings.tokenEstimationRatio"), 2.0, 6.0));
            _Form.Add(Loc.T("tui.settings.autoCompact"), _AutoCompact);
            _Form.Add(Loc.T("tui.settings.contextWarningThreshold"), _ContextWarningThreshold, () => ValidateInt(_ContextWarningThreshold.Value, Loc.T("tui.settings.contextWarningThresholdName"), 50, 95));
            _Form.Add(Loc.T("tui.settings.compactionStrategy"), _CompactionStrategy);
            _Form.Add(Loc.T("tui.settings.compactionPreserveTurns"), _CompactionPreserveTurns, () => ValidateInt(_CompactionPreserveTurns.Value, Loc.T("tui.settings.compactionPreserveTurns"), 1, 10));
            _Form.AddSection(Loc.T("tui.settings.skills"));
            _Form.Add(Loc.T("tui.settings.skills"), _SkillsEnabled);
            _Form.Add(Loc.T("tui.settings.skillRefreshInterval"), _SkillRefreshInterval, () => ValidateInt(_SkillRefreshInterval.Value, Loc.T("tui.settings.skillRefreshIntervalName"), 5, int.MaxValue));
            _Form.Add(Loc.T("tui.settings.skillsDirectory"), _SkillsDirectory);
            _Form.AddSection(Loc.T("tui.settings.sectionTasks"));
            _Form.Add(Loc.T("tui.settings.taskPlanning"), _TaskPlanning);
            _Form.Add(Loc.T("tui.settings.taskParallelism"), _TaskParallelism);
            _Form.AddSection(Loc.T("tui.settings.sectionNetwork"));
            _Form.Add(Loc.T("tui.settings.ignoreCertErrors"), _IgnoreCertErrors);
            _Form.Add(Loc.T("tui.settings.boundaryLines"), _ShowBoundaryLines);
            _Form.AddSection(Loc.T("tui.settings.sectionLargeFiles"));
            _Form.Add(Loc.T("tui.settings.largeFileMode"), _LargeFileMode);
            _Form.Add(Loc.T("tui.settings.inlineThreshold"), _InlineThresholdBytes, () => ValidateInt(_InlineThresholdBytes.Value, Loc.T("tui.settings.inlineThresholdName"), 1024, 10485760));
            _Form.Add(Loc.T("tui.settings.inlineFraction"), _InlineContextWindowFraction, () => ValidateDouble(_InlineContextWindowFraction.Value, Loc.T("tui.settings.inlineFraction"), 0.05, 0.9));
            _Form.Add(Loc.T("tui.settings.summaryChunkLines"), _SummaryChunkLines, () => ValidateInt(_SummaryChunkLines.Value, Loc.T("tui.settings.summaryChunkLines"), 50, 5000));
            _Form.Add(Loc.T("tui.settings.summaryCache"), _SummaryCacheEnabled);
            _Form.Add(Loc.T("tui.settings.summaryCacheRetention"), _SummaryCacheRetentionDays, () => ValidateInt(_SummaryCacheRetentionDays.Value, Loc.T("tui.settings.summaryCacheRetentionName"), 1, 365));
            _Form.AddSection(Loc.T("tui.settings.sectionCloud"));
            _Form.Add(Loc.T("tui.settings.connection"), _CloudEnabled);
            _Form.Add(Loc.T("tui.settings.serverUrl"), _CloudServerUrl, () => ValidateUrl(_CloudServerUrl.Value));
            _Form.Add(Loc.T("tui.settings.machineName"), _CloudMachineName);
            _Form.Add(Loc.T("tui.settings.remoteToolApproval"), _CloudRemoteApproval);
            _Form.SubmitRequested += (sender, e) => Complete();
            _Host = new ScrollingFormHost(_Form);
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            if (key.Code == KeyCode.Escape)
            {
                Close(null);
                return true;
            }

            if (key.Code == KeyCode.Enter && key.Modifiers == KeyModifiers.None)
            {
                Submit();
                return true;
            }

            return _Form.HandleKey(key);
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            // A pasted path or number goes to the focused text field; a paste over a selector is dropped.
            _Form.HandlePaste(text);
            return true;
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            _Host.HandleMouse(mouse);
            return true;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface)
        {
            if (surface == null) throw new ArgumentNullException(nameof(surface));

            int screenWidth = surface.Size.Width;
            int screenHeight = surface.Size.Height;

            int hintRows = 2; // blank + hint/error
            int contentWidth = Math.Max(8, Math.Min(ContentWidth, screenWidth - 2 - (2 * PadX)));
            int formHeight = _Host.MeasureHeight(contentWidth);
            int boxWidth = Math.Min(screenWidth, contentWidth + 2 + (2 * PadX));

            // Cap the box to the screen; when the form is taller than the visible area the content is
            // scrolled to keep the focused field in view (see the scroll offset below).
            int maxContentHeight = Math.Max(1, screenHeight - hintRows - 2 - (2 * PadY));
            int visibleFormHeight = Math.Min(formHeight, maxContentHeight);
            int boxHeight = Math.Min(screenHeight, visibleFormHeight + hintRows + 2 + (2 * PadY));

            int boxX = Math.Max(0, (screenWidth - boxWidth) / 2);
            int boxY = Math.Max(0, (screenHeight - boxHeight) / 2);
            Rect box = new Rect(boxX, boxY, boxWidth, boxHeight);

            surface.Fill(box, Cell.Blank(CellStyle.Default));
            surface.DrawBox(box, CellStyle.Default.WithForeground(Color.FromPalette(8)), _Title);

            int contentX = boxX + 1 + PadX;
            int firstRow = boxY + 1 + PadY;
            int usableHeight = boxHeight - 2 - (2 * PadY) - hintRows;
            if (usableHeight < 1)
            {
                return;
            }

            // The host scrolls the form so the focused field, and any error under it, stays in view.
            _Host.Render(surface, new Rect(contentX, firstRow, contentWidth, usableHeight));

            int hintRow = boxY + boxHeight - 2;
            string? errors = _Host.ErrorSummary;
            if (errors != null)
            {
                surface.DrawText(contentX, hintRow, Trim(errors, contentWidth), CellStyle.Default.WithForeground(Color.FromPalette(9)));
            }
            else
            {
                surface.DrawText(contentX, hintRow, Trim(Loc.T("tui.settings.footerHint"), contentWidth), CellStyle.Default.WithForeground(Color.FromPalette(8)));
            }
        }

        #endregion

        #region Private-Methods

        private void Submit()
        {
            // Submit validates every field, draws each error under its field, focuses the first invalid one,
            // and raises SubmitRequested (handled by Complete) only when the whole form is valid.
            _Form.Submit();
        }

        private void Complete()
        {
            // Apply onto the passed-in instance; the property setters clamp/normalize each value, so the
            // validated form values land within their documented ranges. Nested settings not surfaced here
            // (ExternalSearch, SystemPromptPath) are preserved because the same instance is edited in place.
            _Settings.MaxAgentIterations = ParseInt(_MaxAgentIterations.Value);
            _Settings.MaxTokenBudget = ParseOptionalIntValue(_MaxTokenBudget.Value);
            _Settings.MaxConcurrency = ParseInt(_MaxConcurrency.Value);
            _Settings.Verify.Command = _VerifyCommand.Value;
            _Settings.Verify.MaxAttempts = ParseInt(_VerifyMaxAttempts.Value);
            _Settings.DefaultApprovalPolicy = _ApprovalPolicy.SelectedOption;
            _Settings.ToolAutoApproveSeconds = ParseInt(_ToolAutoApproveSeconds.Value);
            _Settings.DefaultEnqueueBehavior = _EnqueueBehavior.SelectedOption;
            _Settings.ToolTimeoutMs = ParseInt(_ToolTimeout.Value);
            _Settings.ProcessTimeoutMs = ParseInt(_ProcessTimeout.Value);
            _Settings.ContextWindowSafetyMarginPercent = ParseInt(_ContextSafetyMargin.Value);
            _Settings.TokenEstimationRatio = ParseDouble(_TokenEstimationRatio.Value);
            _Settings.AutoCompactEnabled = _AutoCompact.Checked;
            _Settings.ContextWarningThresholdPercent = ParseInt(_ContextWarningThreshold.Value);
            _Settings.CompactionStrategy = _CompactionStrategy.SelectedOption;
            _Settings.CompactionPreserveTurns = ParseInt(_CompactionPreserveTurns.Value);
            _Settings.SkillsEnabled = _SkillsEnabled.Checked;
            _Settings.SkillRefreshIntervalSeconds = ParseInt(_SkillRefreshInterval.Value);
            _Settings.SkillsDirectory = _SkillsDirectory.Value;
            _Settings.TaskPlanningEnabled = _TaskPlanning.Checked;
            _Settings.TaskParallelismEnabled = _TaskParallelism.Checked;
            _Settings.IgnoreCertErrors = _IgnoreCertErrors.Checked;
            _Settings.ShowBoundaryLines = _ShowBoundaryLines.Checked;
            _Settings.Cloud.Enabled = _CloudEnabled.Checked;
            _Settings.Cloud.ServerUrl = _CloudServerUrl.Value;
            _Settings.Cloud.MachineName = _CloudMachineName.Value;
            _Settings.Cloud.AllowRemoteToolApproval = _CloudRemoteApproval.Checked;
            _Settings.Context.LargeFileMode = _LargeFileMode.SelectedOption;
            _Settings.Context.InlineThresholdBytes = ParseInt(_InlineThresholdBytes.Value);
            _Settings.Context.InlineContextWindowFraction = ParseDouble(_InlineContextWindowFraction.Value);
            _Settings.Context.SummaryChunkLines = ParseInt(_SummaryChunkLines.Value);
            _Settings.Context.SummaryCacheEnabled = _SummaryCacheEnabled.Checked;
            _Settings.Context.SummaryCacheRetentionDays = ParseInt(_SummaryCacheRetentionDays.Value);

            Close(_Settings);
        }

        private static void SelectRadio(RadioGroup group, string[] options, string current)
        {
            string candidate = (current ?? string.Empty).Trim();
            int target = 0;
            for (int i = 0; i < options.Length; i++)
            {
                if (string.Equals(options[i], candidate, StringComparison.OrdinalIgnoreCase))
                {
                    target = i;
                    break;
                }
            }

            for (int i = 0; i < target; i++)
            {
                group.HandleKey(KeyEvent.Special(KeyCode.Down));
            }
        }

        private static string? ValidateUrl(string value)
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length == 0) return null;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                return Loc.T("tui.settings.serverUrlInvalid");
            }

            return null;
        }

        private static string? ValidateInt(string value, string label, int min, int max)
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return Loc.T("tui.settings.required", label);
            }

            if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                return Loc.T("tui.settings.wholeNumber", label);
            }

            if (parsed < min || parsed > max)
            {
                return max == int.MaxValue
                    ? Loc.T("tui.settings.atLeast", label, min.ToString(CultureInfo.InvariantCulture))
                    : Loc.T("tui.settings.between", label, min.ToString(CultureInfo.InvariantCulture), max.ToString(CultureInfo.InvariantCulture));
            }

            return null;
        }

        private static string? ValidateOptionalInt(string value, string label, int min, int max)
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            return ValidateInt(trimmed, label, min, max);
        }

        private static string? ValidateDouble(string value, string label, double min, double max)
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return Loc.T("tui.settings.required", label);
            }

            if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                return Loc.T("tui.settings.mustBeNumber", label);
            }

            if (parsed < min || parsed > max)
            {
                return Loc.T("tui.settings.between", label, min.ToString(CultureInfo.InvariantCulture), max.ToString(CultureInfo.InvariantCulture));
            }

            return null;
        }

        private static int ParseInt(string value)
        {
            return int.Parse((value ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        private static double ParseDouble(string value)
        {
            return double.Parse((value ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static int? ParseOptionalIntValue(string value)
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            return int.Parse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        private static string Trim(string text, int width)
        {
            if (width <= 0)
            {
                return string.Empty;
            }

            return text.Length <= width ? text : text.Substring(0, Math.Max(0, width - 1)) + "…";
        }

        #endregion
    }
}
