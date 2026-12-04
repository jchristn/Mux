namespace Mux.Core.Runs
{
    using System;
    using Mux.Core.Interaction;

    /// <summary>
    /// An <c>ask_user</c> question a run is waiting on, as reported by <see cref="RunHandle.PendingQuestions"/>.
    /// Immutable after construction; safe to share across threads.
    /// </summary>
    public sealed class PendingQuestion
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PendingQuestion"/> class.
        /// </summary>
        /// <param name="questionId">The question id. Must not be null.</param>
        /// <param name="request">The question. Must not be null.</param>
        /// <param name="registeredUtc">When the question was registered (UTC).</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public PendingQuestion(string questionId, AskUserRequest request, DateTime registeredUtc)
        {
            QuestionId = questionId ?? throw new ArgumentNullException(nameof(questionId));
            Request = request ?? throw new ArgumentNullException(nameof(request));
            RegisteredUtc = registeredUtc;
        }

        #endregion

        #region Public-Members

        /// <summary>The question id answered through <c>POST /v3.0/api/runs/{runId}/questions/{questionId}/answer</c>. Never null.</summary>
        public string QuestionId { get; }

        /// <summary>The question, its kind, and its options. Never null.</summary>
        public AskUserRequest Request { get; }

        /// <summary>When the question was registered (UTC).</summary>
        public DateTime RegisteredUtc { get; }

        #endregion
    }
}
