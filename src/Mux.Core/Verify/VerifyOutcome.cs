namespace Mux.Core.Verify
{
    using System;
    using Mux.Core.Agent;

    /// <summary>
    /// The result of one verify attempt: the event to emit and, when the failure goes back to the model, the user
    /// message to add.
    /// <para>Thread safety: immutable once constructed.</para>
    /// </summary>
    public sealed class VerifyOutcome
    {
        #region Public-Members

        /// <summary>The completed event to emit. Never null.</summary>
        public VerifyCompletedEvent Event { get; }

        /// <summary>The message for the model, or null when nothing is handed back.</summary>
        public string? FeedbackMessage { get; }

        /// <summary>True when the run should continue with <see cref="FeedbackMessage"/> as a new user turn.</summary>
        public bool HandBack => FeedbackMessage != null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="VerifyOutcome"/> class.
        /// </summary>
        /// <param name="completed">The completed event. Required.</param>
        /// <param name="feedbackMessage">The hand-back message, or null.</param>
        /// <exception cref="ArgumentNullException"><paramref name="completed"/> is null.</exception>
        public VerifyOutcome(VerifyCompletedEvent completed, string? feedbackMessage)
        {
            Event = completed ?? throw new ArgumentNullException(nameof(completed));
            FeedbackMessage = feedbackMessage;
        }

        #endregion
    }
}
