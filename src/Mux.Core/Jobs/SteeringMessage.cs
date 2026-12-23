namespace Mux.Core.Jobs
{
    using System;

    /// <summary>
    /// One message a user sent into a running turn (steering). It is added to the conversation as a user message
    /// before the next model call. Immutable once created.
    /// </summary>
    public sealed class SteeringMessage
    {
        #region Public-Members

        /// <summary>A unique id for the message (<c>str_</c> followed by 32 hex characters). Never null.</summary>
        public string Id { get; }

        /// <summary>The message text, trimmed. Never null or blank.</summary>
        public string Text { get; }

        /// <summary>Where the message came from, for example <c>tui</c>, <c>desktop</c>, <c>rest</c>, or <c>websocket</c>. Never null.</summary>
        public string Source { get; }

        /// <summary>When the inbox accepted the message, in UTC.</summary>
        public DateTime ReceivedUtc { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="SteeringMessage"/> class.
        /// </summary>
        /// <param name="text">The message text. Trimmed; must not be null or blank.</param>
        /// <param name="source">Where the message came from. Null or blank becomes <c>unknown</c>.</param>
        /// <exception cref="ArgumentException"><paramref name="text"/> is null or blank.</exception>
        public SteeringMessage(string text, string? source)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Steering text cannot be null or blank.", nameof(text));
            Id = "str_" + Guid.NewGuid().ToString("N");
            Text = text.Trim();
            Source = string.IsNullOrWhiteSpace(source) ? "unknown" : source.Trim();
            ReceivedUtc = DateTime.UtcNow;
        }

        #endregion
    }
}
