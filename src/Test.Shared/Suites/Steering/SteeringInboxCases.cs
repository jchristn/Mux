namespace Test.Shared.Suites.Steering
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;

    /// <summary>
    /// Unit cases for <see cref="SteeringInbox"/>, <see cref="SteeringMessage"/>, and <see cref="SteeringDelivery"/>.
    /// </summary>
    public static class SteeringInboxCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("InboxPostAndDrain", "Posted messages drain oldest first, trimmed, with their source, and the inbox is then empty", () =>
            {
                SteeringInbox inbox = new SteeringInbox();
                MuxAssert.AreEqual(SteeringPostResultEnum.Accepted, inbox.TryPost("  first  ", "tui", out SteeringMessage? first), "first accepted");
                MuxAssert.AreEqual(SteeringPostResultEnum.Accepted, inbox.TryPost("second", null, out SteeringMessage? second), "second accepted");
                MuxAssert.AreEqual(2, inbox.PendingCount, "two pending");
                MuxAssert.AreEqual("first", first!.Text, "trimmed");
                MuxAssert.AreEqual("tui", first.Source, "source");
                MuxAssert.AreEqual("unknown", second!.Source, "null source");
                MuxAssert.IsTrue(first.Id.StartsWith("str_", StringComparison.Ordinal), "id prefix");
                MuxAssert.AreNotEqual(first.Id, second.Id, "ids differ");
                MuxAssert.IsTrue((DateTime.UtcNow - first.ReceivedUtc).TotalMinutes < 1, "received now");
                IReadOnlyList<SteeringMessage> drained = inbox.Drain();
                MuxAssert.AreEqual(2, drained.Count, "drained both");
                MuxAssert.AreEqual(first.Id, drained[0].Id, "oldest first");
                MuxAssert.AreEqual(0, inbox.PendingCount, "empty");
                MuxAssert.AreEqual(2, inbox.DeliveredCount, "delivered count");
                MuxAssert.AreEqual(0, inbox.Drain().Count, "second drain is empty");
            });
            add("InboxRejectsBlankAndTooLong", "Blank, null, and over-long text throw; exactly the limit is accepted", () =>
            {
                SteeringInbox inbox = new SteeringInbox();
                MuxAssert.Throws<ArgumentException>(() => inbox.TryPost("   ", "x", out _), "blank");
                MuxAssert.Throws<ArgumentException>(() => inbox.TryPost(null!, "x", out _), "null");
                MuxAssert.Throws<ArgumentException>(() => inbox.TryPost(new string('a', SteeringInbox.MaxMessageLength + 1), "x", out _), "too long");
                MuxAssert.AreEqual(SteeringPostResultEnum.Accepted, inbox.TryPost(new string('a', SteeringInbox.MaxMessageLength), "x", out _), "exactly the limit");
                MuxAssert.AreEqual(SteeringPostResultEnum.Accepted, inbox.TryPost("  " + new string('b', SteeringInbox.MaxMessageLength) + "  ", "x", out _), "the limit counts trimmed text");
                MuxAssert.Throws<ArgumentException>(() => new SteeringMessage(" ", "x"), "message rejects blank");
            });
            add("InboxFull", "The inbox refuses the message after MaxPending and accepts again once drained", () =>
            {
                SteeringInbox inbox = new SteeringInbox();
                for (int i = 0; i < SteeringInbox.MaxPending; i++) MuxAssert.AreEqual(SteeringPostResultEnum.Accepted, inbox.TryPost("m" + i, "x", out _), "accepted " + i);
                MuxAssert.AreEqual(SteeringPostResultEnum.Full, inbox.TryPost("overflow", "x", out SteeringMessage? refused), "full");
                MuxAssert.IsNull(refused, "no message when refused");
                MuxAssert.AreEqual(SteeringInbox.MaxPending, inbox.PendingCount, "count unchanged");
                inbox.Drain();
                MuxAssert.AreEqual(SteeringPostResultEnum.Accepted, inbox.TryPost("after", "x", out _), "accepted after drain");
            });
            add("InboxCloseReturnsLeftovers", "Close returns undelivered messages once, refuses later posts, and Reopen accepts again", () =>
            {
                SteeringInbox inbox = new SteeringInbox();
                inbox.TryPost("delivered", "x", out _);
                inbox.Drain();
                inbox.TryPost("left-1", "x", out _);
                inbox.TryPost("left-2", "x", out _);
                IReadOnlyList<SteeringMessage> leftovers = inbox.Close();
                MuxAssert.AreEqual("left-1,left-2", string.Join(",", leftovers.Select((SteeringMessage m) => m.Text)), "leftovers in order");
                MuxAssert.IsTrue(inbox.IsClosed, "closed");
                MuxAssert.AreEqual(0, inbox.PendingCount, "nothing pending");
                MuxAssert.AreEqual(0, inbox.Close().Count, "second close is empty");
                MuxAssert.AreEqual(SteeringPostResultEnum.Closed, inbox.TryPost("late", "x", out SteeringMessage? late), "closed refuses");
                MuxAssert.IsNull(late, "no message");
                inbox.Reopen();
                MuxAssert.IsFalse(inbox.IsClosed, "reopened");
                MuxAssert.AreEqual(SteeringPostResultEnum.Accepted, inbox.TryPost("again", "x", out _), "accepted after reopen");
            });
            add("InboxRaisesChanged", "Changed fires for post, drain, close, and reopen, and not for refused posts or empty drains", () =>
            {
                SteeringInbox inbox = new SteeringInbox();
                int changes = 0;
                inbox.Changed += (object? sender, EventArgs e) => changes++;
                inbox.TryPost("a", "x", out _);
                MuxAssert.AreEqual(1, changes, "post");
                inbox.Drain();
                MuxAssert.AreEqual(2, changes, "drain");
                inbox.Drain();
                MuxAssert.AreEqual(2, changes, "empty drain is quiet");
                inbox.Close();
                MuxAssert.AreEqual(3, changes, "close");
                inbox.TryPost("b", "x", out _);
                MuxAssert.AreEqual(3, changes, "refused post is quiet");
                inbox.Reopen();
                MuxAssert.AreEqual(4, changes, "reopen");
                inbox.Reopen();
                MuxAssert.AreEqual(4, changes, "reopen when open is quiet");
            });
            add("InboxThreadSafe", "Concurrent posts and drains lose and duplicate nothing", () =>
            {
                SteeringInbox inbox = new SteeringInbox();
                List<string> received = new List<string>();
                object sync = new object();
                int posted = 0;
                int done = 0;
                Task drainer = Task.Run(() =>
                {
                    while (System.Threading.Volatile.Read(ref done) == 0)
                    {
                        IReadOnlyList<SteeringMessage> batch = inbox.Drain();
                        lock (sync) received.AddRange(batch.Select((SteeringMessage m) => m.Text));
                        System.Threading.Thread.Yield();
                    }
                });
                Parallel.For(0, 8, (int worker) =>
                {
                    for (int i = 0; i < 25; i++)
                    {
                        string text = worker + "-" + i;
                        while (inbox.TryPost(text, "x", out _) == SteeringPostResultEnum.Full) System.Threading.Thread.Yield();
                        System.Threading.Interlocked.Increment(ref posted);
                    }
                });
                System.Threading.Volatile.Write(ref done, 1);
                drainer.Wait();
                lock (sync) received.AddRange(inbox.Drain().Select((SteeringMessage m) => m.Text));
                MuxAssert.AreEqual(200, posted, "all posted");
                MuxAssert.AreEqual(200, received.Count, "all received once");
                MuxAssert.AreEqual(200, received.Distinct().Count(), "no duplicates");
                MuxAssert.AreEqual(200, inbox.DeliveredCount, "delivered count");
                for (int worker = 0; worker < 8; worker++)
                {
                    List<int> order = received.Where((string t) => t.StartsWith(worker + "-", StringComparison.Ordinal)).Select((string t) => int.Parse(t.Substring(t.IndexOf('-') + 1), System.Globalization.CultureInfo.InvariantCulture)).ToList();
                    MuxAssert.IsTrue(order.SequenceEqual(order.OrderBy((int n) => n)), "per-poster order kept for worker " + worker);
                }
            });
            add("DeliveryAppendsSteeringMessages", "Deliver drains the inbox into user messages marked as steering and returns one event each", () =>
            {
                SteeringInbox inbox = new SteeringInbox();
                inbox.TryPost("one", "rest", out SteeringMessage? one);
                inbox.TryPost("two", "websocket", out _);
                List<ConversationMessage> conversation = new List<ConversationMessage> { new ConversationMessage { Role = RoleEnum.User, Content = "prompt" } };
                IReadOnlyList<RunSteeredEvent> events = SteeringDelivery.Deliver(inbox, conversation, 3);
                MuxAssert.AreEqual(3, conversation.Count, "two appended");
                MuxAssert.IsFalse(conversation[0].Steering, "prompt is not steering");
                MuxAssert.AreEqual(RoleEnum.User, conversation[1].Role, "user role");
                MuxAssert.IsTrue(conversation[1].Steering && conversation[2].Steering, "marked");
                MuxAssert.AreEqual("one", conversation[1].Content, "first text");
                MuxAssert.AreEqual(2, events.Count, "two events");
                MuxAssert.AreEqual(one!.Id, events[0].SteeringId, "steering id");
                MuxAssert.AreEqual("rest", events[0].Source, "source");
                MuxAssert.AreEqual("websocket", events[1].Source, "second source");
                MuxAssert.AreEqual(3, events[0].Iteration, "iteration");
                MuxAssert.AreEqual(one.ReceivedUtc, events[0].ReceivedUtc, "received time");
                MuxAssert.AreEqual(AgentEventTypeEnum.RunSteered, events[0].EventType, "event type");
                MuxAssert.AreEqual(0, SteeringDelivery.Deliver(inbox, conversation, 4).Count, "nothing left");
                MuxAssert.AreEqual(0, SteeringDelivery.Deliver(null, conversation, 4).Count, "null inbox delivers nothing");
                MuxAssert.Throws<ArgumentNullException>(() => SteeringDelivery.Deliver(inbox, null!, 1), "null conversation");
            });
            add("DeliveryInsertAfterPrompt", "InsertAfterPrompt puts steering between the prompt and the answer, in order", () =>
            {
                List<ConversationMessage> turn = new List<ConversationMessage>
                {
                    new ConversationMessage { Role = RoleEnum.User, Content = "old" },
                    new ConversationMessage { Role = RoleEnum.Assistant, Content = "old answer" },
                    new ConversationMessage { Role = RoleEnum.User, Content = "prompt" },
                    new ConversationMessage { Role = RoleEnum.Assistant, Content = "answer" }
                };
                List<RunSteeredEvent> steered = new List<RunSteeredEvent> { new RunSteeredEvent { Text = "s1" }, new RunSteeredEvent { Text = "s2" } };
                SteeringDelivery.InsertAfterPrompt(turn, 2, steered);
                MuxAssert.AreEqual("old|old answer|prompt|s1|s2|answer", string.Join("|", turn.Select((ConversationMessage m) => m.Content)), "order");
                MuxAssert.IsTrue(turn[3].Steering && turn[4].Steering, "marked");
                MuxAssert.IsFalse(turn[2].Steering || turn[5].Steering, "others unmarked");
                SteeringDelivery.InsertAfterPrompt(turn, 2, null);
                MuxAssert.AreEqual(6, turn.Count, "null inserts nothing");
                MuxAssert.Throws<ArgumentOutOfRangeException>(() => SteeringDelivery.InsertAfterPrompt(turn, 6, steered), "index past the end");
                MuxAssert.Throws<ArgumentOutOfRangeException>(() => SteeringDelivery.InsertAfterPrompt(turn, -1, steered), "negative index");
                MuxAssert.Throws<ArgumentNullException>(() => SteeringDelivery.InsertAfterPrompt(null!, 0, steered), "null turn");
                ConversationMessage fromNull = SteeringDelivery.ToConversationMessage(null);
                MuxAssert.AreEqual(string.Empty, fromNull.Content, "null text becomes empty");
                MuxAssert.IsTrue(fromNull.Steering, "marked");
            });
        }

        #endregion
    }
}
