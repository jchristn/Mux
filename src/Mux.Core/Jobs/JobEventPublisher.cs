namespace Mux.Core.Jobs
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Channels;

    /// <summary>
    /// Creates job manager events and publishes them: first to the event channel, then to the manager's subscribers.
    /// <para>Thread safety: safe for concurrent use. It takes no lock; callers publish outside the manager's lock.</para>
    /// </summary>
    internal sealed class JobEventPublisher
    {
        #region Private-Members

        private readonly Channel<JobManagerEvent> _EventChannel = Channel.CreateUnbounded<JobManagerEvent>();
        private readonly Action<JobManagerEvent> _Raise;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="JobEventPublisher"/> class.
        /// </summary>
        /// <param name="raise">Raises the manager's public event for its subscribers.</param>
        internal JobEventPublisher(Action<JobManagerEvent> raise)
        {
            _Raise = raise;
        }

        #endregion

        #region Internal-Methods

        /// <summary>Reads published events until <see cref="Complete"/> is called.</summary>
        /// <param name="cancellationToken">A token to cancel the read.</param>
        /// <returns>An async sequence of manager events.</returns>
        internal IAsyncEnumerable<JobManagerEvent> ReadAllAsync(CancellationToken cancellationToken)
        {
            return _EventChannel.Reader.ReadAllAsync(cancellationToken);
        }

        /// <summary>Closes the event channel; readers end once it is drained.</summary>
        internal void Complete()
        {
            _EventChannel.Writer.TryComplete();
        }

        /// <summary>Publishes a state change, unless the state did not change.</summary>
        /// <param name="job">The job.</param>
        /// <param name="previousState">The state before.</param>
        /// <param name="currentState">The state after.</param>
        internal void PublishStateChanged(Job job, JobState previousState, JobState currentState)
        {
            if (previousState == currentState)
            {
                return;
            }

            Publish(CreateStateChanged(job, previousState, currentState));
        }

        /// <summary>Publishes a job's completion.</summary>
        /// <param name="job">The job.</param>
        /// <param name="finalState">The terminal state.</param>
        /// <param name="errorMessage">The failure message, or empty.</param>
        internal void PublishCompleted(Job job, JobState finalState, string errorMessage)
        {
            Publish(CreateCompleted(job, finalState, errorMessage));
        }

        /// <summary>Publishes an event.</summary>
        /// <param name="managerEvent">The event.</param>
        internal void Publish(JobManagerEvent managerEvent)
        {
            _EventChannel.Writer.TryWrite(managerEvent);
            _Raise(managerEvent);
        }

        /// <summary>Creates a state change event without publishing it.</summary>
        /// <param name="job">The job.</param>
        /// <param name="previousState">The state before.</param>
        /// <param name="currentState">The state after.</param>
        /// <returns>The event.</returns>
        internal static JobStateChangedEvent CreateStateChanged(Job job, JobState previousState, JobState currentState)
        {
            return new JobStateChangedEvent
            {
                JobId = job.Id,
                PreviousState = previousState,
                CurrentState = currentState
            };
        }

        /// <summary>Creates a completion event without publishing it.</summary>
        /// <param name="job">The job.</param>
        /// <param name="finalState">The terminal state.</param>
        /// <param name="errorMessage">The failure message, or empty.</param>
        /// <returns>The event.</returns>
        internal static JobCompletedEvent CreateCompleted(Job job, JobState finalState, string errorMessage)
        {
            return new JobCompletedEvent
            {
                JobId = job.Id,
                FinalState = finalState,
                ErrorMessage = errorMessage
            };
        }

        #endregion
    }
}
