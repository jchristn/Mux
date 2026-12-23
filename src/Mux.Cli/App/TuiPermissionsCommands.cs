namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// The <c>/permissions</c> command of the interactive shell: lists the user's approval rules and the project's,
    /// and adds, removes, reorders, and tests them. Changes are saved to the user's <c>settings.json</c> and apply to
    /// the next tool call of every surface.
    /// </summary>
    internal sealed class TuiPermissionsCommands
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly Func<string> _WorkingDirectory;
        private readonly Func<ApprovalRuleStore> _StoreFactory;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiPermissionsCommands"/> class.
        /// </summary>
        /// <param name="shell">The shell. Must not be null.</param>
        /// <param name="workingDirectory">Returns the working directory whose project rules are shown; null uses the process's.</param>
        /// <param name="storeFactory">Creates the rule store; null uses the active configuration directory.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> is null.</exception>
        internal TuiPermissionsCommands(ITuiShell shell, Func<string>? workingDirectory = null, Func<ApprovalRuleStore>? storeFactory = null)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _WorkingDirectory = workingDirectory ?? Directory.GetCurrentDirectory;
            _StoreFactory = storeFactory ?? (() => new ApprovalRuleStore());
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Handles <c>/permissions [list | add &lt;action&gt; &lt;tool&gt; [pattern] | remove &lt;n&gt; | move &lt;n&gt; &lt;m&gt; | test &lt;tool&gt; &lt;subject&gt;]</c>.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        /// <returns>A task that completes when the command has been handled and any change saved.</returns>
        internal async Task HandleAsync(string argument)
        {
            string[] parts = (argument ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "list";
            string rest = parts.Length > 1 ? parts[1] : string.Empty;
            try
            {
                ApprovalRuleStore store = _StoreFactory();
                switch (verb)
                {
                    case "list":
                        WriteList(store.Load());
                        return;
                    case "add":
                        if (!ApprovalRuleEditing.TryParseAdd(rest, out ApprovalRule? rule, out string error) || rule == null)
                        {
                            _Shell.WriteNotice(Loc.T("tui.permissions.invalid", error));
                            return;
                        }

                        List<ApprovalRule> added = store.Load();
                        added.Add(rule);
                        await store.SaveAsync(added.ConvertAll<ApprovalRule?>(r => r), CancellationToken.None).ConfigureAwait(false);
                        _Shell.WriteNotice(Loc.T("tui.permissions.added", added.Count, rule.ToString()));
                        return;
                    case "remove":
                    case "rm":
                    case "delete":
                        List<ApprovalRule> remaining = store.Load();
                        ApprovalRule? removed = int.TryParse(rest, out int position) ? ApprovalRuleEditing.RemoveAt(remaining, position) : null;
                        if (removed == null)
                        {
                            _Shell.WriteNotice(Loc.T("tui.permissions.badPosition", rest, remaining.Count));
                            return;
                        }

                        await store.SaveAsync(remaining.ConvertAll<ApprovalRule?>(r => r), CancellationToken.None).ConfigureAwait(false);
                        _Shell.WriteNotice(Loc.T("tui.permissions.removed", removed.ToString()));
                        return;
                    case "move":
                        List<ApprovalRule> ordered = store.Load();
                        string[] positions = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (positions.Length != 2 || !int.TryParse(positions[0], out int from) || !int.TryParse(positions[1], out int to) || !ApprovalRuleEditing.Move(ordered, from, to))
                        {
                            _Shell.WriteNotice(Loc.T("tui.permissions.badPosition", rest, ordered.Count));
                            return;
                        }

                        await store.SaveAsync(ordered.ConvertAll<ApprovalRule?>(r => r), CancellationToken.None).ConfigureAwait(false);
                        _Shell.WriteNotice(Loc.T("tui.permissions.moved", from, to));
                        return;
                    case "test":
                        WriteTest(store.Load(), rest);
                        return;
                    default:
                        _Shell.WriteNotice(Loc.T("tui.permissions.usage"));
                        return;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is System.Text.Json.JsonException || ex is InvalidOperationException)
            {
                _Shell.WriteNotice(Loc.T("tui.permissions.error", ex.Message));
            }
        }

        /// <summary>
        /// The synchronous entry point the command catalog calls; the work continues in the background.
        /// </summary>
        /// <param name="argument">The command argument.</param>
        internal void Handle(string argument)
        {
            _ = HandleAsync(argument);
        }

        #endregion

        #region Private-Methods

        private void WriteList(List<ApprovalRule> userRules)
        {
            ProjectSettingsSnapshot project = new ProjectSettingsLoader().Load(_WorkingDirectory());
            ApprovalRuleLoadResult effective = ApprovalRuleLoader.Combine(userRules, project);

            _Shell.WriteNotice(Loc.T("tui.permissions.userTitle", userRules.Count));
            if (userRules.Count == 0) _Shell.WriteNotice(Loc.T("tui.permissions.empty"));
            for (int i = 0; i < userRules.Count; i++) _Shell.WriteNotice("  " + (i + 1) + ". " + userRules[i]);

            if (project.Settings.ApprovalRules.Count > 0)
            {
                _Shell.WriteNotice(Loc.T("tui.permissions.projectTitle", project.FilePath, project.IsTrusted ? Loc.T("tui.permissions.trusted") : Loc.T("tui.permissions.untrusted")));
                foreach (ApprovalRule rule in project.Settings.ApprovalRules)
                {
                    bool skipped = rule.Action == ApprovalRuleActionEnum.Allow && !project.IsTrusted;
                    _Shell.WriteNotice("  - " + rule + (skipped ? " " + Loc.T("tui.permissions.skipped") : string.Empty));
                }
            }

            foreach (string warning in effective.Warnings) _Shell.WriteNotice(warning);
            _Shell.WriteNotice(Loc.T("tui.permissions.footer"));
        }

        private void WriteTest(List<ApprovalRule> userRules, string rest)
        {
            string[] parts = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
            {
                _Shell.WriteNotice(Loc.T("tui.permissions.usage"));
                return;
            }

            string workingDirectory = _WorkingDirectory();
            ApprovalRuleLoadResult effective = ApprovalRuleLoader.Combine(userRules, new ProjectSettingsLoader().Load(workingDirectory));
            ApprovalRuleMatch? match = ApprovalRuleEditing.Explain(effective.Rules, parts[0], parts.Length > 1 ? parts[1] : string.Empty, workingDirectory, out ApprovalSubject subject);
            _Shell.WriteNotice(match == null
                ? Loc.T("tui.permissions.testNoMatch", subject.ToolName, subject.Canonical)
                : Loc.T("tui.permissions.testMatch", subject.ToolName, subject.Canonical, match.ToString()));
        }

        #endregion
    }
}
