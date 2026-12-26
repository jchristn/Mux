namespace Mux.Core.Jobs
{
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Core.Tools;

    /// <summary>
    /// Runs one agent turn for a job with a fresh <see cref="AgentLoop"/>, built from options cloned from a template.
    /// <para>Thread safety: safe for concurrent use by several jobs; each run gets its own options and loop.</para>
    /// </summary>
    internal sealed class AgentLoopJobRunner
    {
        #region Private-Members

        private readonly AgentLoopOptions _TemplateOptions;
        private readonly WriteLease _Lease;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="AgentLoopJobRunner"/> class.
        /// </summary>
        /// <param name="templateOptions">The baseline options, read again at each run.</param>
        /// <param name="lease">The write lease shared by the jobs that work in the shared tree.</param>
        internal AgentLoopJobRunner(AgentLoopOptions templateOptions, WriteLease lease)
        {
            _TemplateOptions = templateOptions;
            _Lease = lease;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Clones the options for the job at once and returns the run, which starts when it is enumerated.
        /// </summary>
        /// <param name="job">The job.</param>
        /// <param name="prompt">The prompt for this turn.</param>
        /// <param name="cancellationToken">Cancels the turn.</param>
        /// <returns>The turn's agent events.</returns>
        internal IAsyncEnumerable<AgentEvent> Run(Job job, string prompt, CancellationToken cancellationToken)
        {
            AgentLoopOptions options = CloneOptionsForJob(_TemplateOptions, job);

            // An isolated job works in its own worktree and does not share the write lease: nothing else
            // writes there, so serializing with the shared tree's jobs would only slow both down.
            options.WriteLease = job.Worktree == null ? _Lease : null;
            if (job.Worktree != null)
            {
                options.WorkingDirectory = job.Worktree.WorkingDirectory;
            }

            options.JobId = job.Id;
            options.OnWriteLeaseWaitChanged = (bool waiting) => ApplyLeaseWaitState(job, waiting);
            options.TaskPlan = job.TaskPlan;
            return RunAgentLoopAsync(options, prompt, cancellationToken);
        }

        #endregion

        #region Private-Methods

        private static void ApplyLeaseWaitState(Job job, bool waiting)
        {
            // Conditional transitions so a lease-wait flip never clobbers a concurrent cancellation or terminal
            // state. Not a manager event; observable via Job.State and the lease's holder and waiter lists.
            if (waiting)
            {
                job.TrySetAwaitingWriteLease();
            }
            else
            {
                job.TryResumeRunningFromLeaseWait();
            }
        }

        private static AgentLoopOptions CloneOptionsForJob(AgentLoopOptions templateOptions, Job job)
        {
            return new AgentLoopOptions(templateOptions.Endpoint)
            {
                ConversationHistory = job.ConversationHistory,
                SystemPrompt = templateOptions.SystemPrompt,
                ApprovalPolicy = job.ApprovalPolicy, ApprovalRules = templateOptions.ApprovalRules, ApprovalRulePersister = templateOptions.ApprovalRulePersister,
                WorkingDirectory = templateOptions.WorkingDirectory,
                MaxIterations = templateOptions.MaxIterations,
                Verbose = templateOptions.Verbose,
                TokenEstimationRatio = templateOptions.TokenEstimationRatio,
                ContextWindowSafetyMarginPercent = templateOptions.ContextWindowSafetyMarginPercent,
                AutoCompactEnabled = templateOptions.AutoCompactEnabled,
                ContextWarningThresholdPercent = templateOptions.ContextWarningThresholdPercent,
                CompactionStrategy = templateOptions.CompactionStrategy,
                CompactionPreserveTurns = templateOptions.CompactionPreserveTurns,
                CommandName = templateOptions.CommandName,
                ConfigDirectory = templateOptions.ConfigDirectory,
                EndpointSelectionSource = templateOptions.EndpointSelectionSource,
                CliOverridesApplied = new List<string>(templateOptions.CliOverridesApplied),
                McpSupported = templateOptions.McpSupported,
                McpConfigured = templateOptions.McpConfigured,
                McpServerCount = templateOptions.McpServerCount,
                BuiltInToolCount = templateOptions.BuiltInToolCount,
                EffectiveToolCount = templateOptions.EffectiveToolCount,
                AdditionalTools = templateOptions.AdditionalTools == null ? null : new List<ToolDefinition>(templateOptions.AdditionalTools),
                ExternalToolProviders = templateOptions.ExternalToolProviders == null ? null : new List<IExternalToolProvider>(templateOptions.ExternalToolProviders),
                PromptUserFunc = templateOptions.PromptUserFunc,
                InteractiveApprovalPrompt = templateOptions.InteractiveApprovalPrompt,
                PermissionPrompt = templateOptions.PermissionPrompt,
                AskUserFunc = templateOptions.AskUserFunc,
                ReviewPlanFunc = templateOptions.ReviewPlanFunc,
                PlanMode = job.PlanMode,
                Hooks = templateOptions.Hooks,
                Verify = templateOptions.Verify, Routing = job.Routing ?? templateOptions.Routing,
                Steering = job.Steering,
                ExternalToolExecutor = templateOptions.ExternalToolExecutor,
                OnRetry = templateOptions.OnRetry,
                MuxSettings = templateOptions.MuxSettings,
                IgnoreCertErrors = templateOptions.IgnoreCertErrors,
                UsageRecorder = templateOptions.UsageRecorder,
                UsageCallKind = templateOptions.UsageCallKind,
                SessionId = job.EffectiveSessionId
            };
        }

        private static async IAsyncEnumerable<AgentEvent> RunAgentLoopAsync(
            AgentLoopOptions options,
            string prompt,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            using (AgentLoop loop = new AgentLoop(options))
            {
                await foreach (AgentEvent agentEvent in loop.RunAsync(prompt, cancellationToken).ConfigureAwait(false))
                {
                    yield return agentEvent;
                }
            }
        }

        #endregion
    }
}
