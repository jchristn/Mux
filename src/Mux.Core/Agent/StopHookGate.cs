namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Plugins;

    /// <summary>
    /// Runs the <c>stop</c> hooks when the model finishes cleanly. A hook that exits 2 asks the model to keep going,
    /// with the hook's stderr (or stdout) as a new user message, at most <see cref="MaxReentries"/> times per run.
    /// <para>Thread safety: not thread-safe; one instance belongs to one run.</para>
    /// </summary>
    public sealed class StopHookGate
    {
        #region Private-Members

        private readonly HookRunner _Runner;
        private readonly int _MaxReentries;
        private int _Reentries = 0;

        #endregion

        #region Public-Members

        /// <summary>The most continuations a stop hook may ask for in one run.</summary>
        public int MaxReentries => _MaxReentries;

        /// <summary>How many continuations have been granted so far.</summary>
        public int Reentries => _Reentries;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="StopHookGate"/> class.
        /// </summary>
        /// <param name="runner">The hook runner. Required.</param>
        /// <param name="maxReentries">The continuation limit per run; clamped to at least 0.</param>
        /// <exception cref="ArgumentNullException"><paramref name="runner"/> is null.</exception>
        public StopHookGate(HookRunner runner, int maxReentries)
        {
            _Runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _MaxReentries = Math.Max(0, maxReentries);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Runs the configured stop hooks and decides whether the run continues.
        /// </summary>
        /// <param name="hooks">The hook registry, or null when no hooks are configured.</param>
        /// <param name="sessionId">The session id for the hook payload.</param>
        /// <param name="workingDirectory">The run's working directory.</param>
        /// <param name="assistantText">The model's final text for this turn.</param>
        /// <param name="cancellationToken">Cancels the hooks.</param>
        /// <returns>The decision; <see cref="StopHookDecision.ContinueMessage"/> is null when the run ends.</returns>
        public async Task<StopHookDecision> EvaluateAsync(PluginRegistry? hooks, string? sessionId, string workingDirectory, string assistantText, CancellationToken cancellationToken)
        {
            StopHookDecision decision = new StopHookDecision();
            IReadOnlyList<HookDefinition> stopHooks = hooks != null ? hooks.HooksFor(HookEventEnum.Stop) : new List<HookDefinition>();
            if (stopHooks.Count == 0) return decision;

            IReadOnlyList<HookRunResult> results = await _Runner.RunHooksAsync(
                stopHooks,
                HookEventEnum.Stop,
                ToolHookPayload.ForStop(sessionId, workingDirectory, _Reentries > 0, assistantText),
                workingDirectory,
                cancellationToken).ConfigureAwait(false);

            string? continueMessage = null;
            string continueHook = string.Empty;
            foreach (HookRunResult result in results)
            {
                if (AgentHookOutcomes.IsFeedback(result))
                {
                    if (continueMessage == null)
                    {
                        continueMessage = AgentHookOutcomes.FirstNonEmpty(result.StdErr, result.StdOut, "A stop hook asked you to continue.");
                        continueHook = result.HookName;
                    }
                }
                else if (AgentHookOutcomes.IsWarning(result))
                {
                    decision.Events.Add(AgentHookOutcomes.Warning("stop", result, string.Empty, string.Empty));
                }
            }

            if (continueMessage == null) return decision;

            if (_Reentries >= _MaxReentries)
            {
                decision.Events.Add(new HookEvent
                {
                    HookEventName = "stop",
                    HookName = continueHook,
                    Outcome = HookEvent.OutcomeWarning,
                    ExitCode = 2,
                    Message = "A stop hook asked to continue again, but the limit of " + _MaxReentries + " continuations per run was reached."
                });
                return decision;
            }

            _Reentries++;
            decision.Events.Add(new HookEvent
            {
                HookEventName = "stop",
                HookName = continueHook,
                Outcome = HookEvent.OutcomeContinued,
                ExitCode = 2,
                Message = continueMessage
            });
            decision.ContinueMessage = "A stop hook asked to continue: " + continueMessage;
            return decision;
        }

        #endregion
    }
}
