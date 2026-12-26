namespace Mux.Cli.App
{
    using System;
    using Mux.Core.Conversation;
    using Mux.Core.Jobs;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Refreshes the sidebar from the active model, the conversation statistics, the loops, and the background processes.
    /// </summary>
    internal sealed class TuiSidebarController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;
        private readonly PricingTable _Pricing;
        private readonly SidebarView _Sidebar;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiSidebarController"/> class.
        /// </summary>
        /// <param name="shell">The shell surface. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <param name="pricing">The prices used for cost estimates. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiSidebarController(ITuiShell shell, TuiContext context, TuiControllers controllers, PricingTable pricing)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
            _Pricing = pricing ?? throw new ArgumentNullException(nameof(pricing));
            _Sidebar = new SidebarView(_Context.SidebarPane);
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Redraws the sidebar. Safe to call from any thread.
        /// </summary>
        internal void Refresh()
        {
            string model;
            string effortLabel;
            string thinkingLabel;
            ConversationStats stats;

            // Read outside the shell lock: the manager takes its own lock, and it calls back into the shell (which takes
            // the shell lock) while a job is submitted.
            Job? focusedJob = _Context.JobManager.FocusedJob;
            lock (_Shell.Sync)
            {
                model = _Context.Model;
                effortLabel = _Context.EffortLabel;
                thinkingLabel = _Context.ThinkingLabel;
                stats = CloneStatsNoLock(focusedJob);
            }

            _Sidebar.EffortLabel = effortLabel;
            _Sidebar.ThinkingLabel = thinkingLabel;
            _Sidebar.LoopLines = _Controllers.Loops.BuildLoopLines();
            _Sidebar.ProcessLines = _Controllers.Processes.BuildProcessLines();
            _Sidebar.Refresh(model, stats);
        }

        #endregion

        #region Private-Methods

        private ConversationStats CloneStatsNoLock(Job? focusedJob)
        {
            Job? planJob = _Context.ActiveJob ?? focusedJob;
            int taskTotal = 0;
            int taskCompleted = 0;
            if (planJob != null)
            {
                Mux.Core.Tasks.TaskPlan plan = planJob.TaskPlan;
                taskTotal = plan.TotalCount;
                taskCompleted = plan.CompletedCount;
            }

            ConversationStats stats = _Context.StatsAggregator.Snapshot(taskTotal, taskCompleted, _Pricing, _Context.Model);
            stats.Busy = _Context.TurnInFlight;
            stats.Queued = _Context.PendingPrompts.Count;
            stats.Steering = _Context.ActiveJob?.Steering.PendingCount ?? 0;
            return stats;
        }

        #endregion
    }
}
