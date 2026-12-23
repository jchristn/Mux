namespace Mux.Core.Jobs
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The messages a user sends into a running turn. A surface posts to it while the run is busy; the agent loop
    /// drains it between iterations, before the next model call and never while a tool call runs. The owner of the
    /// run closes it when the run ends and turns any message still waiting into a queued prompt.
    /// <para>Thread safety: every member is safe to call from any thread.</para>
    /// </summary>
    public sealed class SteeringInbox
    {
        #region Public-Members

        /// <summary>The most undelivered messages the inbox holds. A further post returns <see cref="SteeringPostResultEnum.Full"/>.</summary>
        public const int MaxPending = 32;

        /// <summary>The longest message accepted, in characters (after trimming).</summary>
        public const int MaxMessageLength = 32768;

        /// <summary>Raised after a message is posted, drained, or the inbox is closed or reopened. Handlers run on the caller's thread.</summary>
        public event EventHandler? Changed;

        /// <summary>The number of messages waiting to be delivered.</summary>
        public int PendingCount
        {
            get { lock (_Sync) { return _Pending.Count; } }
        }

        /// <summary>True after <see cref="Close"/> until <see cref="Reopen"/>.</summary>
        public bool IsClosed
        {
            get { lock (_Sync) { return _Closed; } }
        }

        /// <summary>How many messages have been delivered (drained) since the inbox was created.</summary>
        public int DeliveredCount
        {
            get { lock (_Sync) { return _Delivered; } }
        }

        #endregion

        #region Private-Members

        private readonly object _Sync = new object();
        private readonly List<SteeringMessage> _Pending = new List<SteeringMessage>();
        private bool _Closed;
        private int _Delivered;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Posts a message for delivery before the next model call.
        /// </summary>
        /// <param name="text">The message text. Trimmed; must not be blank or longer than <see cref="MaxMessageLength"/>.</param>
        /// <param name="source">Where the message came from (for example <c>tui</c> or <c>rest</c>). Null becomes <c>unknown</c>.</param>
        /// <param name="message">The accepted message, or null when the post was refused.</param>
        /// <returns><see cref="SteeringPostResultEnum.Accepted"/>, or why the message was refused.</returns>
        /// <exception cref="ArgumentException"><paramref name="text"/> is null, blank, or too long.</exception>
        public SteeringPostResultEnum TryPost(string text, string? source, out SteeringMessage? message)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Steering text cannot be null or blank.", nameof(text));
            if (text.Trim().Length > MaxMessageLength) throw new ArgumentException("Steering text is longer than " + MaxMessageLength + " characters.", nameof(text));

            message = null;
            lock (_Sync)
            {
                if (_Closed) return SteeringPostResultEnum.Closed;
                if (_Pending.Count >= MaxPending) return SteeringPostResultEnum.Full;
                message = new SteeringMessage(text, source);
                _Pending.Add(message);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return SteeringPostResultEnum.Accepted;
        }

        /// <summary>
        /// Removes and returns every waiting message, oldest first. Called by the agent loop between iterations.
        /// </summary>
        /// <returns>The messages, possibly empty. Never null.</returns>
        public IReadOnlyList<SteeringMessage> Drain()
        {
            List<SteeringMessage> drained;
            lock (_Sync)
            {
                if (_Pending.Count == 0) return Array.Empty<SteeringMessage>();
                drained = new List<SteeringMessage>(_Pending);
                _Pending.Clear();
                _Delivered += drained.Count;
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return drained;
        }

        /// <summary>
        /// Closes the inbox so further posts return <see cref="SteeringPostResultEnum.Closed"/>, and returns the
        /// messages that were never delivered, oldest first, so the caller can queue them as prompts.
        /// Closing an already closed inbox returns an empty list.
        /// </summary>
        /// <returns>The undelivered messages, possibly empty. Never null.</returns>
        public IReadOnlyList<SteeringMessage> Close()
        {
            List<SteeringMessage> leftovers;
            lock (_Sync)
            {
                if (_Closed) return Array.Empty<SteeringMessage>();
                _Closed = true;
                leftovers = new List<SteeringMessage>(_Pending);
                _Pending.Clear();
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return leftovers;
        }

        /// <summary>
        /// Opens a closed inbox again, for an owner that reuses one inbox across runs. Does nothing when open.
        /// </summary>
        public void Reopen()
        {
            lock (_Sync)
            {
                if (!_Closed) return;
                _Closed = false;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        #endregion
    }
}
