namespace Mux.Core.Agent
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;

    /// <summary>
    /// Moves waiting steering messages into the conversation. The agent loop calls it at the top of each
    /// iteration, so a message lands after the previous step's tool results and before the next model call.
    /// <para>Thread safety: stateless; the conversation list must be owned by the caller.</para>
    /// </summary>
    public static class SteeringDelivery
    {
        #region Public-Methods

        /// <summary>
        /// Drains <paramref name="inbox"/> and appends each message to <paramref name="conversation"/> as a user
        /// message marked <see cref="ConversationMessage.Steering"/>.
        /// </summary>
        /// <param name="inbox">The run's inbox. Null delivers nothing.</param>
        /// <param name="conversation">The conversation sent to the model. Must not be null.</param>
        /// <param name="iteration">The 1-based iteration about to call the model.</param>
        /// <returns>One <see cref="RunSteeredEvent"/> per delivered message, oldest first. Never null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="conversation"/> is null.</exception>
        public static IReadOnlyList<RunSteeredEvent> Deliver(SteeringInbox? inbox, List<ConversationMessage> conversation, int iteration)
        {
            ArgumentNullException.ThrowIfNull(conversation);
            if (inbox == null) return Array.Empty<RunSteeredEvent>();

            IReadOnlyList<SteeringMessage> drained = inbox.Drain();
            if (drained.Count == 0) return Array.Empty<RunSteeredEvent>();

            List<RunSteeredEvent> events = new List<RunSteeredEvent>(drained.Count);
            foreach (SteeringMessage message in drained)
            {
                conversation.Add(ToConversationMessage(message.Text));
                events.Add(new RunSteeredEvent
                {
                    SteeringId = message.Id,
                    Text = message.Text,
                    Source = message.Source,
                    Iteration = iteration,
                    ReceivedUtc = message.ReceivedUtc
                });
            }

            return events;
        }

        /// <summary>
        /// The transcript entry for a delivered steering message: a user message marked as steering.
        /// </summary>
        /// <param name="text">The message text. Null becomes empty.</param>
        /// <returns>The message.</returns>
        public static ConversationMessage ToConversationMessage(string? text)
        {
            return new ConversationMessage { Role = RoleEnum.User, Content = text ?? string.Empty, Steering = true };
        }

        /// <summary>
        /// Inserts the steering messages a turn delivered into a saved turn, right after the turn's prompt, for the
        /// surfaces that save a turn as its prompt and final answer.
        /// </summary>
        /// <param name="turn">The saved messages, ending with the prompt and the answer. Must not be null.</param>
        /// <param name="promptIndex">The index of the turn's prompt in <paramref name="turn"/>.</param>
        /// <param name="steered">The steering events the turn produced, in order. Null inserts nothing.</param>
        /// <exception cref="ArgumentNullException"><paramref name="turn"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="promptIndex"/> is outside <paramref name="turn"/>.</exception>
        public static void InsertAfterPrompt(List<ConversationMessage> turn, int promptIndex, IReadOnlyList<RunSteeredEvent>? steered)
        {
            ArgumentNullException.ThrowIfNull(turn);
            if (promptIndex < 0 || promptIndex >= turn.Count) throw new ArgumentOutOfRangeException(nameof(promptIndex));
            if (steered == null) return;
            for (int i = 0; i < steered.Count; i++) turn.Insert(promptIndex + 1 + i, ToConversationMessage(steered[i].Text));
        }

        #endregion
    }
}
