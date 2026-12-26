namespace Mux.Core.Jobs
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Observability;

    /// <summary>
    /// Runs a started job to its end: creates its isolated worktree when it needs one, runs its queued prompts into its
    /// event channel, finishes the worktree, and marks the job completed, cancelled, or failed.
    /// <para>Thread safety: safe for concurrent use by several jobs. It takes no lock itself.</para>
    /// </summary>
    internal sealed class JobWorker
    {
        #region Private-Members

        private readonly JobManager _Manager;
        private readonly Func<Job, string, CancellationToken, IAsyncEnumerable<AgentEvent>> _AgentRunner;
        private readonly JobEventPublisher _Events;
        private readonly Action<Job> _OnFinished;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="JobWorker"/> class.
        /// </summary>
        /// <param name="manager">The owning manager; its isolation directory and worktree manager are read when used.</param>
        /// <param name="agentRunner">The function that executes one agent turn for a job and prompt.</param>
        /// <param name="events">Publishes the job's final state.</param>
        /// <param name="onFinished">Called last, after the job's event channel is closed, to free its slot.</param>
        internal JobWorker(
            JobManager manager,
            Func<Job, string, CancellationToken, IAsyncEnumerable<AgentEvent>> agentRunner,
            JobEventPublisher events,
            Action<Job> onFinished)
        {
            _Manager = manager;
            _AgentRunner = agentRunner;
            _Events = events;
            _OnFinished = onFinished;
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Runs a job until it has no more prompts, fails, or is cancelled. Job failures are recorded on the job.
        /// </summary>
        /// <param name="job">The job, already in the running state.</param>
        /// <param name="managerCancellationToken">Cancelled when the manager shuts down.</param>
        /// <returns>A task that completes when the job has ended.</returns>
        internal async Task RunAsync(Job job, CancellationToken managerCancellationToken)
        {
            // The worker may have been started from another job's completion path, so the ambient trace context
            // is unrelated: clear it and parent the job span to the context captured at submission instead.
            Activity.Current = null;
            Activity? jobActivity = MuxTelemetry.StartActivity("job", ActivityKind.Internal, job.ParentContext);
            MuxTelemetry.SetTag(jobActivity, MuxTelemetryNames.AttrJobId, job.Id);
            MuxTelemetry.SetTag(jobActivity, MuxTelemetryNames.AttrSessionId, job.EffectiveSessionId);
            RecordQueuedStage(job, jobActivity);
            string jobOutcome = "failed";

            using (CancellationTokenSource linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(
                managerCancellationToken,
                job.CancellationToken))
            {
                try
                {
                    // An isolated job gets its own worktree before its first run; a failure to create one fails the
                    // job rather than silently running it in the shared tree.
                    if (job.Isolation == IsolationModeEnum.Worktree && job.Worktree == null)
                    {
                        string? baseDirectory = _Manager.IsolationDirectoryProvider?.Invoke();
                        if (string.IsNullOrWhiteSpace(baseDirectory))
                        {
                            throw new InvalidOperationException("Worktree isolation needs a working directory, and this job manager has none.");
                        }

                        job.Worktree = await _Manager.Worktrees.CreateAsync(baseDirectory, "job", job.Id, linkedTokenSource.Token).ConfigureAwait(false);
                    }

                    while (true)
                    {
                        linkedTokenSource.Token.ThrowIfCancellationRequested();
                        string? prompt = job.DequeuePromptForRun();
                        if (prompt == null)
                        {
                            break;
                        }

                        Activity? runActivity = MuxTelemetry.StartActivity("stage:run");
                        long runStart = Stopwatch.GetTimestamp();
                        string runOutcome = MuxTelemetryNames.OutcomeError;
                        try
                        {
                            await foreach (AgentEvent agentEvent in _AgentRunner(job, prompt, linkedTokenSource.Token).ConfigureAwait(false))
                            {
                                linkedTokenSource.Token.ThrowIfCancellationRequested();
                                job.RecordEvent(agentEvent);
                                await job.EventWriter.WriteAsync(agentEvent, linkedTokenSource.Token).ConfigureAwait(false);
                            }

                            runOutcome = MuxTelemetryNames.OutcomeSuccess;
                            MuxTelemetry.SetOk(runActivity);
                        }
                        catch (OperationCanceledException)
                        {
                            runOutcome = MuxTelemetryNames.OutcomeCancelled;
                            MuxTelemetry.SetError(runActivity, runOutcome, "job run cancelled");
                            throw;
                        }
                        catch (Exception ex)
                        {
                            MuxTelemetry.RecordException(runActivity, ex);
                            throw;
                        }
                        finally
                        {
                            MuxTelemetry.RecordJobStage(MuxTelemetryNames.StageRun, runOutcome, MuxTelemetry.SecondsSince(runStart));
                            MuxTelemetry.Stop(runActivity);
                        }
                    }

                    await FinishWorktreeAsync(job).ConfigureAwait(false);
                    CompleteWorkerJob(job, JobState.Completed, string.Empty);
                    jobOutcome = "completed";
                    MuxTelemetry.SetOk(jobActivity);
                }
                catch (OperationCanceledException)
                {
                    await FinishWorktreeAsync(job).ConfigureAwait(false);
                    CompleteWorkerJob(job, JobState.Cancelled, string.Empty);
                    jobOutcome = "cancelled";
                    MuxTelemetry.SetError(jobActivity, jobOutcome, "job cancelled");
                }
                catch (Exception exception)
                {
                    MuxTelemetry.RecordException(jobActivity, exception);
                    job.RecordFailure(exception);
                    ErrorEvent errorEvent = new ErrorEvent
                    {
                        Code = "job_failed",
                        Message = exception.Message,
                        FailureCategory = "runtime"
                    };
                    job.RecordEvent(errorEvent);
                    job.EventWriter.TryWrite(errorEvent);
                    await FinishWorktreeAsync(job).ConfigureAwait(false);
                    CompleteWorkerJob(job, JobState.Failed, exception.Message);
                }
                finally
                {
                    MuxTelemetry.SetTag(jobActivity, MuxTelemetryNames.LabelOutcome, jobOutcome);
                    MuxTelemetry.RecordJob(jobOutcome);
                    MuxTelemetry.Stop(jobActivity);

                    job.EventWriter.TryComplete();
                    _OnFinished(job);
                }
            }
        }

        #endregion

        #region Private-Methods

        private static void RecordQueuedStage(Job job, Activity? jobActivity)
        {
            // The queue wait is reconstructed after the fact: from submission to the moment a slot was granted.
            DateTime createdUtc = job.CreatedUtc;
            DateTime startedUtc = job.StartedUtc ?? DateTime.UtcNow;
            double seconds = Math.Max(0, (startedUtc - createdUtc).TotalSeconds);
            MuxTelemetry.RecordJobStage(MuxTelemetryNames.StageQueued, MuxTelemetryNames.OutcomeSuccess, seconds);

            if (jobActivity == null) return;
            Activity? queued = MuxTelemetry.StartActivity("stage:queued", ActivityKind.Internal, jobActivity.Context, new DateTimeOffset(createdUtc, TimeSpan.Zero));
            if (queued != null)
            {
                MuxTelemetry.SetOk(queued);
                queued.SetEndTime(startedUtc);
                MuxTelemetry.Stop(queued);
                Activity.Current = jobActivity;
            }
        }

        // Ends an isolated job's worktree before the job is marked terminal, so anyone waiting on the job sees its
        // outcome. Never throws: a cleanup problem is reported on the outcome instead.
        private async Task FinishWorktreeAsync(Job job)
        {
            if (job.Worktree == null || job.WorktreeOutcome != null)
            {
                return;
            }

            try
            {
                job.WorktreeOutcome = await _Manager.Worktrees.FinishAsync(job.Worktree, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                job.WorktreeOutcome = new Mux.Core.Worktrees.WorktreeOutcome
                {
                    Name = job.Worktree.Name,
                    Path = job.Worktree.Path,
                    Branch = job.Worktree.Branch,
                    BaseCommit = job.Worktree.BaseCommit,
                    Changed = true,
                    Warning = "Could not finish the worktree: " + ex.Message
                };
            }
        }

        private void CompleteWorkerJob(Job job, JobState finalState, string errorMessage)
        {
            JobState previousState = job.SetState(finalState);
            _Events.PublishStateChanged(job, previousState, finalState);
            _Events.PublishCompleted(job, finalState, errorMessage);
        }

        #endregion
    }
}
