namespace Mux.Core.Jobs
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Observability;

    /// <summary>
    /// Owns the live set of jobs, schedules queued work under a concurrency cap, and pumps each
    /// job's agent events into an isolated per-job channel.
    /// </summary>
    public class JobManager : IAsyncDisposable
    {
        #region Private-Members

        private readonly object _SyncRoot = new object();
        private readonly JobList _Jobs = new JobList();
        private readonly Dictionary<string, Task> _Workers = new Dictionary<string, Task>();
        private readonly JobScheduler _Scheduler = new JobScheduler();
        private readonly WriteLease _WriteLease;
        private readonly CancellationTokenSource _ShutdownTokenSource = new CancellationTokenSource();
        private readonly JobEventPublisher _Events;
        private readonly JobWorker _Worker;
        private int _MaxConcurrency = 3;
        private string _SessionId;
        private bool _Disposed = false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="JobManager"/> class.
        /// </summary>
        /// <param name="agentRunner">The function that executes one agent turn for a job and prompt.</param>
        /// <param name="maxConcurrency">The maximum number of active jobs. Values below one are treated as one.</param>
        /// <param name="sessionId">Optional owning session id. A new id is generated when omitted.</param>
        /// <param name="writeLease">Optional shared workspace write lease. A new lease is created when omitted.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="agentRunner"/> is null.</exception>
        public JobManager(
            Func<Job, string, CancellationToken, IAsyncEnumerable<AgentEvent>> agentRunner,
            int maxConcurrency = 3,
            string? sessionId = null,
            WriteLease? writeLease = null)
        {
            if (agentRunner is null) throw new ArgumentNullException(nameof(agentRunner));

            _Events = new JobEventPublisher((JobManagerEvent managerEvent) => EventPublished?.Invoke(this, managerEvent));
            _Worker = new JobWorker(this, agentRunner, _Events, ReleaseWorker);
            _MaxConcurrency = Math.Max(1, maxConcurrency);
            _SessionId = string.IsNullOrWhiteSpace(sessionId) ? Guid.NewGuid().ToString("N") : sessionId;
            _WriteLease = writeLease ?? new WriteLease();

            MuxTelemetry.RegisterGaugeSource(MuxTelemetryNames.JobsQueued, this, (object owner) => ((JobManager)owner).CountJobs(false));
            MuxTelemetry.RegisterGaugeSource(MuxTelemetryNames.JobsActive, this, (object owner) => ((JobManager)owner).CountJobs(true));
            MuxTelemetry.RegisterGaugeSource(MuxTelemetryNames.JobsCapacity, this, (object owner) => ((JobManager)owner)._MaxConcurrency);
        }

        /// <summary>
        /// Creates a manager that constructs a fresh <see cref="AgentLoop"/> for each job turn.
        /// </summary>
        /// <param name="templateOptions">The baseline agent-loop options to clone for each job.</param>
        /// <param name="maxConcurrency">The maximum number of active jobs.</param>
        /// <param name="sessionId">Optional owning session id.</param>
        /// <returns>A configured <see cref="JobManager"/>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="templateOptions"/> is null.</exception>
        public static JobManager CreateForAgentLoop(
            AgentLoopOptions templateOptions,
            int maxConcurrency = 3,
            string? sessionId = null)
        {
            if (templateOptions is null) throw new ArgumentNullException(nameof(templateOptions));

            WriteLease lease = new WriteLease();
            AgentLoopJobRunner runner = new AgentLoopJobRunner(templateOptions, lease);
            return new JobManager(
                runner.Run,
                maxConcurrency,
                sessionId,
                lease)
            {
                IsolationDirectoryProvider = () => templateOptions.WorkingDirectory
            };
        }

        #endregion

        #region Public-Events

        /// <summary>
        /// Raised whenever a manager event is published.
        /// </summary>
        public event EventHandler<JobManagerEvent>? EventPublished;

        #endregion

        #region Public-Members

        /// <summary>
        /// The configured maximum number of active jobs. Values below one are treated as one.
        /// </summary>
        public int MaxConcurrency
        {
            get
            {
                lock (_SyncRoot)
                {
                    return _MaxConcurrency;
                }
            }
            set
            {
                lock (_SyncRoot)
                {
                    _MaxConcurrency = Math.Max(1, value);
                }

                StartEligibleJobs();
            }
        }

        /// <summary>
        /// The owning session identifier for jobs created by this manager.
        /// </summary>
        public string SessionId
        {
            get
            {
                lock (_SyncRoot)
                {
                    return _SessionId;
                }
            }
        }

        /// <summary>
        /// The shared workspace write lease that serializes mutating tools across this manager's jobs
        /// while letting read-only tools run concurrently.
        /// </summary>
        public WriteLease WriteLease
        {
            get => _WriteLease;
        }

        /// <summary>
        /// Snapshot of all jobs known to the manager in scheduling order.
        /// </summary>
        public IReadOnlyList<Job> Jobs
        {
            get
            {
                lock (_SyncRoot)
                {
                    return new List<Job>(_Jobs.Items);
                }
            }
        }

        /// <summary>
        /// The currently focused job, or null when no job has focus.
        /// </summary>
        public Job? FocusedJob
        {
            get
            {
                lock (_SyncRoot)
                {
                    return _Jobs.Focused;
                }
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Reads manager events until the manager is disposed.
        /// </summary>
        /// <param name="cancellationToken">A token to cancel the read.</param>
        /// <returns>An async sequence of manager events.</returns>
        public IAsyncEnumerable<JobManagerEvent> ReadEventsAsync(CancellationToken cancellationToken)
        {
            return _Events.ReadAllAsync(cancellationToken);
        }

        /// <summary>
        /// Submits a prompt using the default approval policy and focused job history.
        /// </summary>
        /// <param name="prompt">The prompt to submit.</param>
        /// <param name="cancellationToken">A token to observe before enqueueing.</param>
        /// <returns>The created job.</returns>
        public Task<Job> SubmitAsync(string prompt, CancellationToken cancellationToken)
        {
            return SubmitAsync(prompt, ApprovalPolicyEnum.Ask, null, cancellationToken);
        }

        /// <summary>
        /// Submits a prompt and starts it immediately when a concurrency slot is available.
        /// </summary>
        /// <param name="prompt">The prompt to submit.</param>
        /// <param name="approvalPolicy">The per-job approval policy.</param>
        /// <param name="conversationHistory">Optional history to fork; focused history is used when null.</param>
        /// <param name="cancellationToken">A token to observe before enqueueing.</param>
        /// <returns>The created job.</returns>
        public Task<Job> SubmitAsync(
            string prompt,
            ApprovalPolicyEnum approvalPolicy,
            IEnumerable<ConversationMessage>? conversationHistory,
            CancellationToken cancellationToken)
        {
            return AddJobAsync(prompt, approvalPolicy, conversationHistory, cancellationToken);
        }

        /// <summary>
        /// Submits a prompt, letting the caller configure the job (for example plan mode or a seeded task plan) before
        /// it can start.
        /// </summary>
        /// <param name="prompt">The prompt to submit.</param>
        /// <param name="approvalPolicy">The per-job approval policy.</param>
        /// <param name="conversationHistory">Optional history to fork; focused history is used when null.</param>
        /// <param name="configure">Called with the new job before it is published or started. Null skips it.</param>
        /// <param name="cancellationToken">A token to observe before enqueueing.</param>
        /// <returns>The created job.</returns>
        public Task<Job> SubmitAsync(
            string prompt,
            ApprovalPolicyEnum approvalPolicy,
            IEnumerable<ConversationMessage>? conversationHistory,
            Action<Job>? configure,
            CancellationToken cancellationToken)
        {
            return AddJobAsync(prompt, approvalPolicy, conversationHistory, cancellationToken, configure);
        }

        /// <summary>
        /// Enqueues a prompt and starts it when the scheduler allows.
        /// </summary>
        /// <param name="prompt">The prompt to enqueue.</param>
        /// <param name="approvalPolicy">The per-job approval policy.</param>
        /// <param name="conversationHistory">Optional history to fork; focused history is used when null.</param>
        /// <param name="cancellationToken">A token to observe before enqueueing.</param>
        /// <returns>The created job.</returns>
        public Task<Job> EnqueueAsync(
            string prompt,
            ApprovalPolicyEnum approvalPolicy,
            IEnumerable<ConversationMessage>? conversationHistory,
            CancellationToken cancellationToken)
        {
            return AddJobAsync(prompt, approvalPolicy, conversationHistory, cancellationToken);
        }

        /// <summary>
        /// Enqueues a prompt with an isolation mode. A <see cref="IsolationModeEnum.Worktree"/> job runs in its own git
        /// worktree (created from <see cref="IsolationDirectoryProvider"/>) without the shared write lease; when it ends,
        /// the worktree is removed if nothing changed, or kept with its changes committed on a <c>mux/job/&lt;id&gt;</c>
        /// branch, and <see cref="Job.WorktreeOutcome"/> reports which.
        /// </summary>
        /// <param name="prompt">The prompt to enqueue.</param>
        /// <param name="approvalPolicy">The per-job approval policy.</param>
        /// <param name="conversationHistory">Optional history to fork; focused history is used when null.</param>
        /// <param name="isolation">Where the job works.</param>
        /// <param name="cancellationToken">A token to observe before enqueueing.</param>
        /// <returns>The created job.</returns>
        public Task<Job> EnqueueAsync(
            string prompt,
            ApprovalPolicyEnum approvalPolicy,
            IEnumerable<ConversationMessage>? conversationHistory,
            IsolationModeEnum isolation,
            CancellationToken cancellationToken)
        {
            return AddJobAsync(prompt, approvalPolicy, conversationHistory, cancellationToken, (Job job) => job.Isolation = isolation);
        }

        /// <summary>
        /// Returns the directory isolated jobs branch their worktree from (any directory inside the repository). Set
        /// by <see cref="CreateForAgentLoop"/> to the template's working directory; null makes isolated jobs fail.
        /// </summary>
        public Func<string>? IsolationDirectoryProvider { get; set; }

        /// <summary>
        /// The manager that creates and cleans up isolated worktrees. Defaults to a new <see cref="Mux.Core.Worktrees.WorktreeManager"/>.
        /// </summary>
        public Mux.Core.Worktrees.WorktreeManager Worktrees { get; set; } = new Mux.Core.Worktrees.WorktreeManager();

        /// <summary>
        /// Appends a follow-up prompt to an existing non-terminal job.
        /// </summary>
        /// <param name="jobId">The target job id.</param>
        /// <param name="prompt">The follow-up prompt.</param>
        /// <param name="cancellationToken">A token to observe before enqueueing.</param>
        /// <returns>True when the follow-up was added; false when the job was not found.</returns>
        public Task<bool> AddFollowUpAsync(string jobId, string prompt, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(jobId)) throw new ArgumentException("Job id cannot be null or empty.", nameof(jobId));

            bool added = false;
            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                Job? job = _Jobs.Find(jobId);
                if (job == null)
                {
                    return Task.FromResult(false);
                }

                job.AddFollowUp(prompt);
                added = true;
            }

            if (added)
            {
                StartEligibleJobs();
            }

            return Task.FromResult(added);
        }

        /// <summary>
        /// Cancels a job if it exists and is not terminal.
        /// </summary>
        /// <param name="jobId">The target job id.</param>
        /// <param name="cancellationToken">A token to observe before cancellation.</param>
        /// <returns>True when cancellation was requested; false when the job was missing or terminal.</returns>
        public Task<bool> CancelAsync(string jobId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(jobId)) throw new ArgumentException("Job id cannot be null or empty.", nameof(jobId));

            Job? job = null;
            JobState previousState = JobState.Queued;
            bool completeImmediately = false;
            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                job = _Jobs.Find(jobId);
                if (job == null || job.IsTerminal)
                {
                    return Task.FromResult(false);
                }

                previousState = job.SetState(JobState.Cancelled);
                job.CancellationTokenSource.Cancel();
                completeImmediately = previousState == JobState.Queued || previousState == JobState.Paused;
            }

            _Events.PublishStateChanged(job, previousState, JobState.Cancelled);

            if (completeImmediately)
            {
                job.EventWriter.TryComplete();
                _Events.PublishCompleted(job, JobState.Cancelled, string.Empty);
                StartEligibleJobs();
            }

            return Task.FromResult(true);
        }

        /// <summary>
        /// Cancels every non-terminal job.
        /// </summary>
        /// <param name="cancellationToken">A token to observe before cancellation.</param>
        /// <returns>A task that completes after cancellation has been requested.</returns>
        public async Task CancelAllAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            List<string> jobIds = new List<string>();
            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                foreach (Job job in _Jobs.Items)
                {
                    if (!job.IsTerminal)
                    {
                        jobIds.Add(job.Id);
                    }
                }
            }

            foreach (string jobId in jobIds)
            {
                await CancelAsync(jobId, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Pauses a queued job so the scheduler will skip it.
        /// </summary>
        /// <param name="jobId">The target job id.</param>
        /// <param name="cancellationToken">A token to observe before pausing.</param>
        /// <returns>True when the job was paused; otherwise false.</returns>
        public Task<bool> PauseAsync(string jobId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(jobId)) throw new ArgumentException("Job id cannot be null or empty.", nameof(jobId));

            Job? job = null;
            JobState previousState = JobState.Queued;
            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                job = _Jobs.Find(jobId);
                if (job == null || job.State != JobState.Queued)
                {
                    return Task.FromResult(false);
                }

                previousState = job.SetState(JobState.Paused);
            }

            _Events.PublishStateChanged(job, previousState, JobState.Paused);
            return Task.FromResult(true);
        }

        /// <summary>
        /// Resumes a paused job by returning it to the queued state.
        /// </summary>
        /// <param name="jobId">The target job id.</param>
        /// <param name="cancellationToken">A token to observe before resuming.</param>
        /// <returns>True when the job was resumed; otherwise false.</returns>
        public Task<bool> ResumeAsync(string jobId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(jobId)) throw new ArgumentException("Job id cannot be null or empty.", nameof(jobId));

            Job? job = null;
            JobState previousState = JobState.Paused;
            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                job = _Jobs.Find(jobId);
                if (job == null || job.State != JobState.Paused)
                {
                    return Task.FromResult(false);
                }

                previousState = job.SetState(JobState.Queued);
            }

            _Events.PublishStateChanged(job, previousState, JobState.Queued);
            StartEligibleJobs();
            return Task.FromResult(true);
        }

        /// <summary>
        /// Reorders a job in the scheduler list.
        /// </summary>
        /// <param name="jobId">The target job id.</param>
        /// <param name="newIndex">The zero-based destination index in the full job list.</param>
        /// <param name="cancellationToken">A token to observe before reordering.</param>
        /// <returns>True when the job was moved; otherwise false.</returns>
        public Task<bool> ReorderAsync(string jobId, int newIndex, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(jobId)) throw new ArgumentException("Job id cannot be null or empty.", nameof(jobId));

            bool moved = false;
            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                int currentIndex = _Jobs.IndexOf(jobId);
                if (currentIndex < 0)
                {
                    return Task.FromResult(false);
                }

                int boundedIndex = Math.Clamp(newIndex, 0, _Jobs.Items.Count - 1);
                if (currentIndex == boundedIndex)
                {
                    return Task.FromResult(true);
                }

                _Jobs.Move(currentIndex, boundedIndex);
                moved = true;
            }

            if (moved)
            {
                StartEligibleJobs();
            }

            return Task.FromResult(true);
        }

        /// <summary>
        /// Focuses an existing job.
        /// </summary>
        /// <param name="jobId">The target job id.</param>
        /// <returns>True when focus changed; false when the job was not found.</returns>
        public bool Focus(string jobId)
        {
            if (string.IsNullOrWhiteSpace(jobId)) throw new ArgumentException("Job id cannot be null or empty.", nameof(jobId));

            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                Job? job = _Jobs.Find(jobId);
                if (job == null)
                {
                    return false;
                }

                _Jobs.Focus(job);
                return true;
            }
        }

        /// <summary>
        /// Gets a job by id.
        /// </summary>
        /// <param name="jobId">The job id.</param>
        /// <returns>The matching job, or null.</returns>
        public Job? GetJob(string jobId)
        {
            if (string.IsNullOrWhiteSpace(jobId)) throw new ArgumentException("Job id cannot be null or empty.", nameof(jobId));

            lock (_SyncRoot)
            {
                return _Jobs.Find(jobId);
            }
        }

        /// <summary>
        /// Disposes the manager, cancelling any non-terminal jobs.
        /// </summary>
        /// <returns>A task that completes when active workers have observed cancellation.</returns>
        public async ValueTask DisposeAsync()
        {
            List<Task> workers = new List<Task>();
            List<JobStateChangedEvent> stateEvents = new List<JobStateChangedEvent>();
            List<JobCompletedEvent> completedEvents = new List<JobCompletedEvent>();

            lock (_SyncRoot)
            {
                if (_Disposed)
                {
                    return;
                }

                _Disposed = true;
                MuxTelemetry.UnregisterGaugeSources(this);
                _ShutdownTokenSource.Cancel();

                foreach (Job job in _Jobs.Items)
                {
                    if (!job.IsTerminal)
                    {
                        JobState previousState = job.SetState(JobState.Cancelled);
                        job.CancellationTokenSource.Cancel();
                        job.EventWriter.TryComplete();
                        stateEvents.Add(JobEventPublisher.CreateStateChanged(job, previousState, JobState.Cancelled));
                        completedEvents.Add(JobEventPublisher.CreateCompleted(job, JobState.Cancelled, string.Empty));
                    }
                }

                foreach (Task worker in _Workers.Values)
                {
                    workers.Add(worker);
                }
            }

            foreach (JobStateChangedEvent stateEvent in stateEvents)
            {
                _Events.Publish(stateEvent);
            }

            foreach (JobCompletedEvent completedEvent in completedEvents)
            {
                _Events.Publish(completedEvent);
            }

            try
            {
                await Task.WhenAll(workers).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }

            _Events.Complete();
            _ShutdownTokenSource.Dispose();
        }

        #endregion

        #region Private-Methods

        private Task<Job> AddJobAsync(
            string prompt,
            ApprovalPolicyEnum approvalPolicy,
            IEnumerable<ConversationMessage>? conversationHistory,
            CancellationToken cancellationToken,
            Action<Job>? configure = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(prompt))
                throw new ArgumentException("Prompt cannot be null or empty.", nameof(prompt));

            Job job;
            lock (_SyncRoot)
            {
                ThrowIfDisposedNoLock();
                job = _Jobs.AddNew(_SessionId, prompt, approvalPolicy, conversationHistory, configure);
            }

            _Events.Publish(new JobAddedEvent(job));
            StartEligibleJobs();
            return Task.FromResult(job);
        }

        private void StartEligibleJobs()
        {
            List<JobStateChangedEvent> stateEvents = new List<JobStateChangedEvent>();

            lock (_SyncRoot)
            {
                if (_Disposed)
                {
                    return;
                }

                IReadOnlyList<Job> startableJobs = _Scheduler.SelectStartableJobs(_Jobs.Items, _MaxConcurrency);
                foreach (Job job in startableJobs)
                {
                    JobState previousState = job.SetState(JobState.Running);
                    stateEvents.Add(JobEventPublisher.CreateStateChanged(job, previousState, JobState.Running));
                    _Workers[job.Id] = Task.Run(() => _Worker.RunAsync(job, _ShutdownTokenSource.Token));
                }
            }

            foreach (JobStateChangedEvent stateEvent in stateEvents)
            {
                _Events.Publish(stateEvent);
            }
        }

        private void ReleaseWorker(Job job)
        {
            lock (_SyncRoot)
            {
                _Workers.Remove(job.Id);
            }

            StartEligibleJobs();
        }

        private long CountJobs(bool active)
        {
            lock (_SyncRoot)
            {
                return active
                    ? _Jobs.Items.Count((Job j) => JobScheduler.IsActiveState(j.State))
                    : _Jobs.Items.Count((Job j) => j.State == JobState.Queued);
            }
        }

        private void ThrowIfDisposedNoLock()
        {
            if (_Disposed)
            {
                throw new ObjectDisposedException(nameof(JobManager));
            }
        }

        #endregion
    }
}
