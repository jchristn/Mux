namespace Test.Shared.Suites.RetryRewind
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using Mux.Core.Checkpoints;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server.Models;
    using static Test.Shared.Suites.RetryRewind.RetryTestSupport;

    /// <summary>
    /// Pure cases for the conversation half of a rewind: turn starts, cuts, keep counts, the message origin, the checkpoint
    /// model, and the <c>session_rewound</c> frame.
    /// </summary>
    public static class ConversationRewindCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("TurnStartLast", "The last turn starts at the last typed user message", () =>
            {
                MuxAssert.AreEqual(2, ConversationRewind.FindLastTurnStart(TwoTurns()), "second prompt");
            });
            add("TurnStartEmpty", "An empty conversation, or one with no user message, has no turn start", () =>
            {
                MuxAssert.AreEqual(-1, ConversationRewind.FindLastTurnStart(new List<ConversationMessage>()), "empty");
                MuxAssert.AreEqual(-1, ConversationRewind.FindLastTurnStart(new List<ConversationMessage> { Assistant("hi"), ConversationMessage.ModelSwitch("ep", "m") }), "no user");
            });
            add("TurnStartSkipsOrigins", "Verify, stop-hook, and steering messages are inside a turn, not its start", () =>
            {
                foreach (string origin in new[] { ConversationMessageOrigins.Verify, ConversationMessageOrigins.StopHook, ConversationMessageOrigins.Steering })
                {
                    List<ConversationMessage> history = new List<ConversationMessage> { User("one"), Assistant("a1"), User("fix it"), ToolCallRequest("c1"), Tool("c1", "ok"), Assistant("done"), User("feedback", origin), Assistant("fixed") };
                    MuxAssert.AreEqual(2, ConversationRewind.FindLastTurnStart(history), origin + " skipped");
                }
            });
            add("TurnStartSkipsDisplayOnly", "A display-only user notice is never a turn start", () =>
            {
                List<ConversationMessage> history = new List<ConversationMessage> { User("one"), Assistant("a1"), new ConversationMessage { Role = Mux.Core.Enums.RoleEnum.User, Content = "note", DisplayOnly = true } };
                MuxAssert.AreEqual(0, ConversationRewind.FindLastTurnStart(history), "display-only skipped");
            });
            add("IsTurnStartRoles", "Only a user message can start a turn", () =>
            {
                MuxAssert.IsTrue(ConversationRewind.IsTurnStart(User("x")), "user");
                MuxAssert.IsFalse(ConversationRewind.IsTurnStart(Assistant("x")), "assistant");
                MuxAssert.IsFalse(ConversationRewind.IsTurnStart(Tool("c", "x")), "tool");
                MuxAssert.IsFalse(ConversationRewind.IsTurnStart(null), "null");
                MuxAssert.IsFalse(ConversationRewind.IsTurnStart(User("x", "verify")), "verify origin");
            });
            add("CutSplits", "Cut keeps the leading messages and returns the rest in order", () =>
            {
                ConversationCut cut = ConversationRewind.Cut(TwoTurns(), 2);
                MuxAssert.AreEqual("user:one|assistant:a1", Describe(cut.Kept), "kept");
                MuxAssert.AreEqual("user:two|assistant:a2", Describe(cut.Removed), "removed");
            });
            add("CutClamps", "Cut clamps a negative or oversized length", () =>
            {
                MuxAssert.AreEqual(0, ConversationRewind.Cut(TwoTurns(), -5).Kept.Count, "negative keeps none");
                MuxAssert.AreEqual(4, ConversationRewind.Cut(TwoTurns(), 99).Kept.Count, "oversized keeps all");
                MuxAssert.AreEqual(0, ConversationRewind.Cut(TwoTurns(), 99).Removed.Count, "oversized cuts none");
            });
            add("CutDoesNotModifyInput", "Cut leaves the input list alone", () =>
            {
                List<ConversationMessage> history = TwoTurns();
                ConversationCut cut = ConversationRewind.Cut(history, 1);
                cut.Kept.Clear();
                MuxAssert.AreEqual(4, history.Count, "input untouched");
            });
            add("NullArgumentsThrow", "The rewind helpers reject a null conversation", () =>
            {
                MuxAssert.Throws<ArgumentNullException>(() => ConversationRewind.FindLastTurnStart(null!), "find");
                MuxAssert.Throws<ArgumentNullException>(() => ConversationRewind.Cut(null!, 0), "cut");
                MuxAssert.Throws<ArgumentNullException>(() => ConversationRewind.ResolveKeepCount(null!, 0), "resolve");
                MuxAssert.Throws<ArgumentNullException>(() => new ConversationCut(null!, new List<ConversationMessage>()), "cut kept");
                MuxAssert.Throws<ArgumentNullException>(() => new TurnRewindResult(null, null!), "rewind result");
            });
            add("ResolveKeepRecorded", "A recorded length that fits wins over the turn start", () =>
            {
                MuxAssert.AreEqual(1, ConversationRewind.ResolveKeepCount(TwoTurns(), 1), "recorded");
                MuxAssert.AreEqual(4, ConversationRewind.ResolveKeepCount(TwoTurns(), 4), "recorded at the end");
                MuxAssert.AreEqual(0, ConversationRewind.ResolveKeepCount(TwoTurns(), 0), "recorded at zero");
            });
            add("ResolveKeepFallback", "An unknown or oversized length falls back to the last turn start, else keeps everything", () =>
            {
                MuxAssert.AreEqual(2, ConversationRewind.ResolveKeepCount(TwoTurns(), -1), "unknown");
                MuxAssert.AreEqual(2, ConversationRewind.ResolveKeepCount(TwoTurns(), 50), "oversized");
                MuxAssert.AreEqual(1, ConversationRewind.ResolveKeepCount(new List<ConversationMessage> { Assistant("x") }, -1), "no turn keeps all");
            });
            add("CheckpointDefaults", "A checkpoint without conversation information reports unknown and no redo messages", () =>
            {
                Checkpoint checkpoint = new Checkpoint("abc", null);
                MuxAssert.AreEqual(Checkpoint.UnknownConversationLength, checkpoint.ConversationLength, "unknown");
                MuxAssert.AreEqual(0, checkpoint.RedoConversation.Count, "no redo messages");
                MuxAssert.AreEqual(string.Empty, checkpoint.Label, "null label");
            });
            add("CheckpointNormalizesAndCopies", "A checkpoint clamps a negative length and copies the redo messages", () =>
            {
                List<ConversationMessage> tail = new List<ConversationMessage> { User("x") };
                Checkpoint checkpoint = new Checkpoint("abc", "l", -40, tail);
                tail.Clear();
                MuxAssert.AreEqual(-1, checkpoint.ConversationLength, "clamped");
                MuxAssert.AreEqual(1, checkpoint.RedoConversation.Count, "copied");
                MuxAssert.Throws<ArgumentException>(() => new Checkpoint(" ", "l", 1, null), "blank sha");
            });
            add("MarkerNormalizes", "A turn marker turns null into empty and a negative length into zero", () =>
            {
                TurnMarker marker = new TurnMarker(null, -3);
                MuxAssert.AreEqual(string.Empty, marker.Prompt, "prompt");
                MuxAssert.AreEqual(0, marker.ConversationLength, "length");
            });
            add("OriginJson", "Origin is saved as origin and left out when null", () =>
            {
                string withOrigin = JsonSerializer.Serialize(User("x", "verify"));
                string without = JsonSerializer.Serialize(User("x"));
                MuxAssert.Contains("\"origin\":\"verify\"", withOrigin, "written");
                MuxAssert.DoesNotContain("origin", without, "omitted");
                ConversationMessage back = JsonSerializer.Deserialize<ConversationMessage>(withOrigin)!;
                MuxAssert.AreEqual("verify", back.Origin, "read back");
            });
            add("OriginDtoRoundTrip", "The REST message DTO carries origin both ways and trims a blank one to null", () =>
            {
                ChatMessageDto dto = ChatMessageMapper.ToDto(User("x", "stop_hook"));
                MuxAssert.AreEqual("stop_hook", dto.Origin, "to dto");
                MuxAssert.AreEqual("stop_hook", ChatMessageMapper.ToModel(dto).Origin, "to model");
                dto.Origin = "   ";
                MuxAssert.IsNull(ChatMessageMapper.ToModel(dto).Origin, "blank becomes null");
                MuxAssert.IsNull(ChatMessageMapper.ToDto(User("x")).Origin, "typed prompt has none");
            });
            add("MergeKeepsOrigin", "The anti-truncation merge keeps a stored origin when a surface re-saves without it", () =>
            {
                List<ConversationMessage> existing = new List<ConversationMessage> { User("one"), Assistant("a1"), User("fb", "verify"), Assistant("fixed") };
                List<ConversationMessage> incoming = new List<ConversationMessage> { User("one"), Assistant("a1"), new ConversationMessage { Role = Mux.Core.Enums.RoleEnum.User, Content = "fb", Telemetry = null }, Assistant("fixed"), User("next"), Assistant("a3") };
                existing[2].Telemetry = new MessageTelemetry { Model = "m" };
                List<ConversationMessage> merged = SessionMergePolicy.Reconcile(existing, incoming);
                MuxAssert.AreEqual("verify", merged[2].Origin, "origin restored with the telemetry copy");
            });
            add("NoticeFrameRoundTrip", "session_rewound serializes every field and reads back", () =>
            {
                SessionRewoundNotice notice = new SessionRewoundNotice { SessionId = "s1", MessageCount = 4, RemovedCount = 2, FilesRestored = true };
                string frame = notice.ToFrameJson();
                using JsonDocument doc = JsonDocument.Parse(frame);
                MuxAssert.AreEqual("session_rewound", doc.RootElement.GetProperty("eventType").GetString(), "event type");
                SessionRewoundNotice back = SessionRewoundNotice.FromFrame(doc.RootElement)!;
                MuxAssert.AreEqual("s1", back.SessionId, "id");
                MuxAssert.AreEqual(4, back.MessageCount, "count");
                MuxAssert.AreEqual(2, back.RemovedCount, "removed");
                MuxAssert.IsTrue(back.FilesRestored, "files");
            });
            add("NoticeFrameTolerant", "A malformed or foreign frame reads as defaults or null", () =>
            {
                using JsonDocument other = JsonDocument.Parse("{\"eventType\":\"transcript_changed\",\"sessionId\":\"s\"}");
                MuxAssert.IsNull(SessionRewoundNotice.FromFrame(other.RootElement), "other event");
                using JsonDocument array = JsonDocument.Parse("[1]");
                MuxAssert.IsNull(SessionRewoundNotice.FromFrame(array.RootElement), "not an object");
                using JsonDocument bad = JsonDocument.Parse("{\"eventType\":\"session_rewound\",\"sessionId\":5,\"messageCount\":\"x\",\"filesRestored\":\"yes\"}");
                SessionRewoundNotice notice = SessionRewoundNotice.FromFrame(bad.RootElement)!;
                MuxAssert.AreEqual(string.Empty, notice.SessionId, "bad id");
                MuxAssert.AreEqual(0, notice.MessageCount, "bad count");
                MuxAssert.IsFalse(notice.FilesRestored, "bad bool");
            });
            add("NoticeClamps", "Notice counts never go negative and a null id becomes empty", () =>
            {
                SessionRewoundNotice notice = new SessionRewoundNotice { SessionId = null!, MessageCount = -1, RemovedCount = -9 };
                MuxAssert.AreEqual(string.Empty, notice.SessionId, "id");
                MuxAssert.AreEqual(0, notice.MessageCount, "count");
                MuxAssert.AreEqual(0, notice.RemovedCount, "removed");
            });
            add("RegistryRewindOrder", "NotifySessionRewound reaches rewind, transcript, and list listeners in that order", () =>
            {
                RunRegistry runs = new RunRegistry();
                List<string> order = new List<string>();
                runs.AddRewindListener(n => order.Add("rewind:" + n.SessionId + ":" + n.MessageCount));
                runs.AddTranscriptListener(id => order.Add("transcript:" + id));
                runs.AddSessionsListener(id => order.Add("sessions:" + id));
                runs.NotifySessionRewound(new SessionRewoundNotice { SessionId = "s9", MessageCount = 3 });
                MuxAssert.AreEqual("rewind:s9:3|transcript:s9|sessions:s9", string.Join("|", order), "order");
            });
            add("RegistryRewindIgnoresEmpty", "A notice without a session id, or null, notifies nobody; a failing listener does not stop the rest", () =>
            {
                RunRegistry runs = new RunRegistry();
                int calls = 0;
                runs.AddRewindListener(n => throw new InvalidOperationException("boom"));
                runs.AddRewindListener(n => calls++);
                runs.NotifySessionRewound(new SessionRewoundNotice());
                runs.NotifySessionRewound(null!);
                MuxAssert.AreEqual(0, calls, "nothing for empty");
                runs.NotifySessionRewound(new SessionRewoundNotice { SessionId = "s" });
                MuxAssert.AreEqual(1, calls, "second listener still ran");
            });
            add("RegistryRemoveListener", "A removed rewind listener is not called", () =>
            {
                RunRegistry runs = new RunRegistry();
                int calls = 0;
                Action<SessionRewoundNotice> listener = n => calls++;
                runs.AddRewindListener(listener);
                runs.RemoveRewindListener(listener);
                runs.AddRewindListener(null!);
                runs.NotifySessionRewound(new SessionRewoundNotice { SessionId = "s" });
                MuxAssert.AreEqual(0, calls, "removed");
            });
        }

        #endregion
    }
}
