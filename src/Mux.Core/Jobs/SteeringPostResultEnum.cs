namespace Mux.Core.Jobs
{
    /// <summary>
    /// The result of posting a message to a <see cref="SteeringInbox"/>.
    /// </summary>
    public enum SteeringPostResultEnum
    {
        /// <summary>The message was accepted and will be delivered before the next model call.</summary>
        Accepted,

        /// <summary>The run has ended, so the message was not accepted. Send it as a new (queued) prompt instead.</summary>
        Closed,

        /// <summary>The inbox already holds <see cref="SteeringInbox.MaxPending"/> undelivered messages.</summary>
        Full
    }
}
