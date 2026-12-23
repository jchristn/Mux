namespace Mux.Core.Approvals
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Core.Tools;

    /// <summary>
    /// Default per-job approval router. Decides each tool call in this order:
    /// <list type="number">
    /// <item>A matching hard deny rule refuses the call, under every policy.</item>
    /// <item>The <see cref="ApprovalPolicyEnum.AutoApprove"/> policy approves.</item>
    /// <item>A matching allow rule approves (also under <see cref="ApprovalPolicyEnum.Deny"/>, so headless runs can be
    /// given a safe list); under <see cref="ApprovalPolicyEnum.Deny"/> everything else is refused.</item>
    /// <item>A matching deny rule refuses; a matching ask rule prompts even when a grant or AutoSafe would approve.</item>
    /// <item>"Always" grants remembered in this router approve.</item>
    /// <item>AutoSafe approves read-only and allowlisted tools; anything else prompts.</item>
    /// </list>
    /// Rules are evaluated last-match-wins (see <see cref="ApprovalRuleSet"/>). An "always allow this tool" or "always
    /// allow this pattern" answer adds an allow rule to this router and saves it through the persister.
    /// <para>Thread safety: thread-safe; intended to be created once per job so concurrent jobs resolve approvals
    /// independently.</para>
    /// </summary>
    public sealed class ApprovalRouter : IApprovalRouter
    {
        #region Private-Members

        private readonly object _SyncRoot = new object();
        private readonly ApprovalPolicyEnum _Policy;
        private readonly HashSet<string> _AlwaysApprovedTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _AutoSafeAllowlist = new List<string>();
        private readonly ApprovalRuleSet _Rules;
        private readonly string? _WorkingDirectory;
        private readonly IApprovalRulePersister? _Persister;
        private bool _AlwaysApproveSession = false;

        #endregion

        #region Public-Members

        /// <summary>The rules this router applies, including rules granted during the run. Never null.</summary>
        public ApprovalRuleSet Rules => _Rules;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRouter"/> class with no approval rules.
        /// </summary>
        /// <param name="policy">The approval policy to enforce.</param>
        /// <param name="autoSafeAllowlist">
        /// Optional tool names or glob patterns (the <c>--allow-tools</c> syntax: <c>*</c>, <c>?</c>, and <c>|</c>
        /// between alternatives) that <see cref="ApprovalPolicyEnum.AutoSafe"/> auto-approves in addition to
        /// read-only tools. Ignored under other policies.
        /// </param>
        public ApprovalRouter(ApprovalPolicyEnum policy, IEnumerable<string>? autoSafeAllowlist = null)
            : this(policy, autoSafeAllowlist, null, null, null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRouter"/> class.
        /// </summary>
        /// <param name="policy">The approval policy to enforce.</param>
        /// <param name="autoSafeAllowlist">Tool names or globs AutoSafe approves besides read-only tools; null for none.</param>
        /// <param name="rules">The approval rules; null for none.</param>
        /// <param name="workingDirectory">The run's working directory, for path subjects; null uses the process's.</param>
        /// <param name="persister">Saves rules granted from prompts; null keeps them for this router only.</param>
        public ApprovalRouter(
            ApprovalPolicyEnum policy,
            IEnumerable<string>? autoSafeAllowlist,
            ApprovalRuleSet? rules,
            string? workingDirectory,
            IApprovalRulePersister? persister)
        {
            _Policy = policy;
            _Rules = rules ?? new ApprovalRuleSet();
            _WorkingDirectory = workingDirectory;
            _Persister = persister;

            if (autoSafeAllowlist != null)
            {
                foreach (string toolName in autoSafeAllowlist)
                {
                    if (!string.IsNullOrWhiteSpace(toolName))
                    {
                        _AutoSafeAllowlist.Add(toolName.Trim());
                    }
                }
            }
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public async Task<bool> RequestApprovalAsync(
            ApprovalRequest request,
            Func<ApprovalRequest, CancellationToken, Task<ApprovalDecision>> escalate,
            CancellationToken cancellationToken)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));
            if (escalate is null) throw new ArgumentNullException(nameof(escalate));

            cancellationToken.ThrowIfCancellationRequested();

            ApprovalSubject subject = ApprovalSubjectBuilder.Build(request.ToolName, request.ArgumentsSummary, _WorkingDirectory);
            request.Subject = subject.Canonical;
            request.SuggestedPattern = ApprovalPatternSuggester.Suggest(subject);
            ApprovalRuleMatch? match = _Rules.Evaluate(subject);
            request.MatchedRule = match?.ToString();

            lock (_SyncRoot)
            {
                if (match != null && match.IsHardDeny) return RefuseByRule(request, match);
                if (_Policy == ApprovalPolicyEnum.AutoApprove) return true;
                if (match != null && match.Action == ApprovalRuleActionEnum.Allow) return true;
                if (_Policy == ApprovalPolicyEnum.Deny) return match != null && match.Action == ApprovalRuleActionEnum.Deny ? RefuseByRule(request, match) : false;
                if (match != null && match.Action == ApprovalRuleActionEnum.Deny) return RefuseByRule(request, match);

                bool forcedAsk = match != null && match.Action == ApprovalRuleActionEnum.Ask;
                if (!forcedAsk)
                {
                    if (_AlwaysApproveSession || _AlwaysApprovedTools.Contains(request.ToolName)) return true;

                    // AutoSafe auto-approves read-only tools and any allowlisted tool.
                    if (_Policy == ApprovalPolicyEnum.AutoSafe
                        && (request.MutationKind == ToolMutationKind.ReadOnly || IsAllowlisted(request.ToolName)))
                    {
                        return true;
                    }
                }
            }

            // A prompt is required (Ask, AutoSafe on a mutating tool, or an ask rule).
            ApprovalDecision decision = await escalate(request, cancellationToken).ConfigureAwait(false);

            ApprovalRule? granted = null;
            lock (_SyncRoot)
            {
                switch (decision)
                {
                    case ApprovalDecision.AlwaysThisSession:
                        _AlwaysApproveSession = true;
                        return true;
                    case ApprovalDecision.AlwaysThisTool:
                        _AlwaysApprovedTools.Add(request.ToolName);
                        return true;
                    case ApprovalDecision.AlwaysToolSaved:
                        granted = new ApprovalRule(request.ToolName, null, ApprovalRuleActionEnum.Allow);
                        break;
                    case ApprovalDecision.AlwaysPatternSaved:
                        string? pattern = string.IsNullOrWhiteSpace(request.ChosenPattern) ? request.SuggestedPattern : request.ChosenPattern;
                        if (string.IsNullOrWhiteSpace(pattern))
                        {
                            // Never widen a pattern answer into an allow-everything rule.
                            request.SaveError = "No pattern could be suggested for this call; the call was approved once.";
                            return true;
                        }

                        granted = new ApprovalRule(request.ToolName, pattern, ApprovalRuleActionEnum.Allow);
                        break;
                    case ApprovalDecision.Approved:
                        return true;
                    default:
                        return false;
                }
            }

            await GrantAsync(request, granted, cancellationToken).ConfigureAwait(false);
            return true;
        }

        /// <inheritdoc/>
        public void PromoteToAutoApprove()
        {
            lock (_SyncRoot)
            {
                _AlwaysApproveSession = true;
            }
        }

        #endregion

        #region Private-Methods

        private async Task GrantAsync(ApprovalRequest request, ApprovalRule rule, CancellationToken cancellationToken)
        {
            if (!ApprovalGlob.IsValid(rule.Pattern, out string reason))
            {
                request.SaveError = "The pattern " + reason + "; the call was approved once.";
                return;
            }

            rule.Source = ApprovalRuleSourceEnum.User;
            _Rules.Add(rule);
            request.SavedRule = rule.ToString();
            if (_Persister == null) return;

            try
            {
                await _Persister.PersistAsync(rule, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
            {
                request.SaveError = "Could not save the rule: " + ex.Message;
            }
        }

        private static bool RefuseByRule(ApprovalRequest request, ApprovalRuleMatch match)
        {
            string note = string.IsNullOrEmpty(match.Rule.Description) ? string.Empty : " (" + match.Rule.Description + ")";
            request.RuleDenyMessage = "denied by approval rule " + match + note;
            return false;
        }

        private bool IsAllowlisted(string toolName)
        {
            foreach (string pattern in _AutoSafeAllowlist)
            {
                if (ToolGovernance.MatchesToolPattern(toolName, pattern))
                {
                    return true;
                }
            }

            return false;
        }

        #endregion
    }
}
