namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Reads and writes the user's approval rules (<c>approvalRules</c> in <c>settings.json</c>) for the editors, the
    /// REST API, and "always allow" answers. Writes go through <see cref="SettingsStore"/>, which preserves every other
    /// setting and never writes environment overrides. Project rules are read-only here; they live in the project's
    /// checked-in <c>.mux/settings.json</c>.
    /// <para>Thread safety: calls within one process are serialized by a process-wide lock; separate processes rely on
    /// the settings file lock, so two processes appending at the same instant may each read before the other writes.</para>
    /// </summary>
    public sealed class ApprovalRuleStore : IApprovalRulePersister
    {
        #region Private-Members

        private static readonly SemaphoreSlim _Gate = new SemaphoreSlim(1, 1);
        private readonly string _ConfigDirectory;

        #endregion

        #region Public-Members

        /// <summary>The configuration directory this store reads and writes.</summary>
        public string ConfigDirectory => _ConfigDirectory;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory; null or blank uses the active one.</param>
        public ApprovalRuleStore(string? configDirectory = null)
        {
            _ConfigDirectory = string.IsNullOrWhiteSpace(configDirectory) ? SettingsLoader.GetConfigDirectory() : configDirectory;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the user's rules, in order.
        /// </summary>
        /// <returns>The rules (copies, source <see cref="ApprovalRuleSourceEnum.User"/>). Never null.</returns>
        public List<ApprovalRule> Load()
        {
            MuxSettings settings = new SettingsStore(_ConfigDirectory).LoadPersisted();
            return ApprovalRuleValidator.NormalizeList(settings.ApprovalRules, ApprovalRuleSourceEnum.User);
        }

        /// <summary>
        /// Load the user's rules, in order.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The rules. Never null.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<ApprovalRule>> LoadAsync(CancellationToken token)
        {
            await _Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return Load();
            }
            finally
            {
                _Gate.Release();
            }
        }

        /// <summary>
        /// Replace the user's rules.
        /// </summary>
        /// <param name="rules">The new rules, in order.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The rules as saved. Never null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
        /// <exception cref="ApprovalRuleValidationException">The rules are not valid; nothing is written.</exception>
        /// <exception cref="ConfigFileJsonException">settings.json does not parse; it is left untouched.</exception>
        /// <exception cref="System.IO.IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<ApprovalRule>> SaveAsync(IReadOnlyList<ApprovalRule?> rules, CancellationToken token)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            List<string> errors = ApprovalRuleValidator.Validate(rules);
            if (errors.Count > 0) throw new ApprovalRuleValidationException(errors);
            await _Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                SettingsStore store = new SettingsStore(_ConfigDirectory);
                MuxSettings settings = store.LoadPersisted();
                settings.ApprovalRules = ApprovalRuleValidator.NormalizeList(rules, ApprovalRuleSourceEnum.User);
                await store.SaveAsync(settings, token).ConfigureAwait(false);
                return ApprovalRuleValidator.NormalizeList(settings.ApprovalRules, ApprovalRuleSourceEnum.User);
            }
            finally
            {
                _Gate.Release();
            }
        }

        /// <summary>
        /// Append a rule at the end of the user's rules (where it wins), unless an equivalent rule is already last.
        /// </summary>
        /// <param name="rule">The rule.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>True when the rule was written; false when an equivalent rule was already last.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
        /// <exception cref="ApprovalRuleValidationException">The rule is not valid, or the list is full.</exception>
        /// <exception cref="ConfigFileJsonException">settings.json does not parse; it is left untouched.</exception>
        /// <exception cref="System.IO.IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<bool> AppendAsync(ApprovalRule rule, CancellationToken token)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            await _Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                SettingsStore store = new SettingsStore(_ConfigDirectory);
                MuxSettings settings = store.LoadPersisted();
                List<ApprovalRule> rules = ApprovalRuleValidator.NormalizeList(settings.ApprovalRules, ApprovalRuleSourceEnum.User);
                if (rules.Count > 0 && rules[rules.Count - 1].IsEquivalentTo(rule)) return false;
                ApprovalRule copy = rule.Clone();
                copy.Source = ApprovalRuleSourceEnum.User;
                rules.Add(copy);
                List<string> errors = ApprovalRuleValidator.Validate(rules.ConvertAll<ApprovalRule?>(r => r));
                if (errors.Count > 0) throw new ApprovalRuleValidationException(errors);
                settings.ApprovalRules = rules;
                await store.SaveAsync(settings, token).ConfigureAwait(false);
                return true;
            }
            finally
            {
                _Gate.Release();
            }
        }

        /// <inheritdoc/>
        public Task<bool> PersistAsync(ApprovalRule rule, CancellationToken token)
        {
            return AppendAsync(rule, token);
        }

        #endregion
    }
}
