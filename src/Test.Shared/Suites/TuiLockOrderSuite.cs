namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// Touchstone suite for the lock order between the terminal shell and the job manager. The manager calls the shell
    /// while it holds its own lock, so the shell must never call the manager while it holds the shell lock; doing both
    /// froze the terminal when a prompt was submitted as a turn finished.
    /// </summary>
    public static class TuiLockOrderSuite
    {
        private const string SuiteId = "TuiLockOrder";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the lock order cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Terminal shell and job manager lock order",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(SuiteId, "SidebarRefresh", "Refreshing the sidebar during a submit does not hold the shell lock while it waits for the job manager", (CancellationToken ct) =>
                        VerifyAsync((ITuiShell shell, MuxTuiApp app) => shell.RefreshSidebar(), ct)),
                    new TestCaseDescriptor(SuiteId, "TasksModal", "Opening the task list during a submit does not hold the shell lock while it waits for the job manager", (CancellationToken ct) =>
                        VerifyAsync((ITuiShell shell, MuxTuiApp app) => app.Controllers.Turns.OpenTasksModal(), ct))
                });
        }

        #region Private-Methods

        // The configure callback runs under the manager's lock, as TuiTurnRunner's does. While it is held, the shell
        // action starts on another thread and waits for the manager; the shell lock must still be free to take here.
        private static async Task VerifyAsync(Action<ITuiShell, MuxTuiApp> action, CancellationToken ct)
        {
            JobManager manager = new JobManager(IdleRunner, maxConcurrency: 1);
            await using (manager.ConfigureAwait(false))
            {
                using (MuxTuiApp app = new MuxTuiApp(new HeadlessBackend(140, 30), manager, "demo", ApprovalPolicyEnum.AutoApprove))
                {
                    ITuiShell shell = app;
                    Task? refresh = null;
                    bool acquired = false;
                    Action<Job> configure = (Job job) =>
                    {
                        using (ManualResetEventSlim started = new ManualResetEventSlim(false))
                        {
                            refresh = Task.Factory.StartNew(
                                () =>
                                {
                                    started.Set();
                                    action(shell, app);
                                },
                                CancellationToken.None,
                                TaskCreationOptions.LongRunning,
                                TaskScheduler.Default);
                            started.Wait(ct);
                            Thread.Sleep(300); // long enough for the action to reach the manager's lock
                        }

                        acquired = Monitor.TryEnter(shell.Sync, TimeSpan.FromSeconds(3));
                        if (acquired) Monitor.Exit(shell.Sync);
                    };

                    await manager.SubmitAsync("prompt", ApprovalPolicyEnum.AutoApprove, null, configure, ct).ConfigureAwait(false);
                    await refresh!.WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
                    MuxAssert.IsTrue(acquired, "the shell lock was free while the action waited for the job manager");
                }
            }
        }

        private static async IAsyncEnumerable<AgentEvent> IdleRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield break;
        }

        #endregion
    }
}
