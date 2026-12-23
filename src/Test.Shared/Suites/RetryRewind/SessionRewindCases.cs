namespace Test.Shared.Suites.RetryRewind
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.WebSockets;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using static Test.Shared.Suites.RetryRewind.RetryTestSupport;

    /// <summary>
    /// The store and mirror half of a rewind: <see cref="SessionService.RewindConversationAsync"/> bypassing the
    /// anti-truncation merge, and the WebSocket hub turning <c>notify_rewound</c> into <c>session_rewound</c> for
    /// session viewers and for <see cref="SessionMirrorClient"/>.
    /// </summary>
    public static class SessionRewindCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("StoreRewindShortens", "Rewinding the store saves the shorter conversation and keeps every other field", (CancellationToken ct) => WithStoreAsync(async store =>
            {
                await SaveSessionAsync(store, "s1", TwoTurns(), "/work").ConfigureAwait(false);
                SessionService service = new SessionService(store);
                SessionSnapshot? saved = await service.RewindConversationAsync("s1", new List<ConversationMessage> { User("one"), Assistant("a1") }, ct).ConfigureAwait(false);
                MuxAssert.IsNotNull(saved, "saved");
                SessionSnapshot loaded = (await store.LoadAsync("s1", ct).ConfigureAwait(false))!;
                MuxAssert.AreEqual("user:one|assistant:a1", Describe(loaded.ConversationHistory), "shorter");
                MuxAssert.AreEqual("Retry test", loaded.Title, "title kept");
                MuxAssert.IsTrue(loaded.TitlePinned, "pin kept");
                MuxAssert.AreEqual("/work", loaded.WorkingDirectory, "directory kept");
                MuxAssert.AreEqual(3, loaded.CompactionCount, "compactions kept");
                MuxAssert.AreEqual("keep-me", loaded.Labels[0], "labels kept");
                MuxAssert.IsTrue(loaded.UpdatedUtc > DateTime.UtcNow.AddMinutes(-1), "updated");
            }));
            add("MergeWouldRefuse", "The ordinary persist path refuses the same shortening, which is why rewinds bypass it", (CancellationToken ct) => WithStoreAsync(async store =>
            {
                await SaveSessionAsync(store, "s1", TwoTurns(), string.Empty).ConfigureAwait(false);
                SessionService service = new SessionService(store);
                SessionSnapshot incoming = (await store.LoadAsync("s1", ct).ConfigureAwait(false))!;
                incoming.ConversationHistory = new List<ConversationMessage> { User("one"), Assistant("a1") };
                await service.PersistConversationAsync(incoming, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4, (await store.LoadAsync("s1", ct).ConfigureAwait(false))!.ConversationHistory.Count, "merge kept the longer history");
            }));
            add("StoreRewindToEmpty", "Rewinding to an empty conversation saves an empty conversation", (CancellationToken ct) => WithStoreAsync(async store =>
            {
                await SaveSessionAsync(store, "s1", TwoTurns(), string.Empty).ConfigureAwait(false);
                await new SessionService(store).RewindConversationAsync("s1", new List<ConversationMessage>(), ct).ConfigureAwait(false);
                MuxAssert.AreEqual(0, (await store.LoadAsync("s1", ct).ConfigureAwait(false))!.ConversationHistory.Count, "empty");
            }));
            add("StoreRewindMissing", "Rewinding an unknown session returns null and creates nothing", (CancellationToken ct) => WithStoreAsync(async store =>
            {
                SessionSnapshot? result = await new SessionService(store).RewindConversationAsync("nope", TwoTurns(), ct).ConfigureAwait(false);
                MuxAssert.IsNull(result, "null");
                MuxAssert.IsNull(await store.LoadAsync("nope", ct).ConfigureAwait(false), "nothing created");
            }));
            add("StoreRewindCopies", "The saved conversation is a copy of the list passed in", (CancellationToken ct) => WithStoreAsync(async store =>
            {
                await SaveSessionAsync(store, "s1", TwoTurns(), string.Empty).ConfigureAwait(false);
                List<ConversationMessage> kept = new List<ConversationMessage> { User("one") };
                SessionSnapshot? saved = await new SessionService(store).RewindConversationAsync("s1", kept, ct).ConfigureAwait(false);
                kept.Add(Assistant("later"));
                MuxAssert.AreEqual(1, saved!.ConversationHistory.Count, "copy");
            }));
            add("StoreRewindThenAppend", "After a rewind, a normal persist of a new turn appends to the shorter conversation", (CancellationToken ct) => WithStoreAsync(async store =>
            {
                await SaveSessionAsync(store, "s1", TwoTurns(), string.Empty).ConfigureAwait(false);
                SessionService service = new SessionService(store);
                await service.RewindConversationAsync("s1", new List<ConversationMessage> { User("one"), Assistant("a1") }, ct).ConfigureAwait(false);
                SessionSnapshot next = (await store.LoadAsync("s1", ct).ConfigureAwait(false))!;
                next.ConversationHistory.Add(User("two again"));
                next.ConversationHistory.Add(Assistant("better"));
                await service.PersistConversationAsync(next, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("user:one|assistant:a1|user:two again|assistant:better", Describe((await store.LoadAsync("s1", ct).ConfigureAwait(false))!.ConversationHistory), "appended");
            }));
            add("StoreRewindNullThrows", "Rewinding with a null conversation or blank id throws", (CancellationToken ct) => WithStoreAsync(async store =>
            {
                SessionService service = new SessionService(store);
                await MuxAssert.ThrowsAsync<ArgumentNullException>(() => service.RewindConversationAsync("s1", null!, ct), "null conversation").ConfigureAwait(false);
                await MuxAssert.ThrowsAsync<ArgumentException>(() => service.RewindConversationAsync(" ", TwoTurns(), ct), "blank id").ConfigureAwait(false);
            }));
            add("HubRelaysNotifyRewound", "A notify_rewound from one socket reaches a session subscriber as session_rewound, then transcript_changed", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                string ws = baseUrl.Replace("http://", "ws://") + "/v3.0/ws";
                using ClientWebSocket viewer = new ClientWebSocket();
                await Test.Shared.Support.TestWebSockets.Bearer(viewer, ApiKey).ConnectAsync(new Uri(ws), ct).ConfigureAwait(false);
                await ReceiveAsync(viewer, ct).ConfigureAwait(false);
                await SendAsync(viewer, "{\"action\":\"subscribe\",\"sessionId\":\"s-hub\"}", ct).ConfigureAwait(false);
                await Task.Delay(250, ct).ConfigureAwait(false);

                using (ClientWebSocket producer = new ClientWebSocket())
                {
                    await Test.Shared.Support.TestWebSockets.Bearer(producer, ApiKey).ConnectAsync(new Uri(ws), ct).ConfigureAwait(false);
                    await ReceiveAsync(producer, ct).ConfigureAwait(false);
                    await SendAsync(producer, "{\"action\":\"notify_rewound\",\"sessionId\":\"s-hub\",\"messageCount\":2,\"removedCount\":5,\"filesRestored\":true}", ct).ConfigureAwait(false);
                }

                JsonElement rewound = await ReceiveEventAsync(viewer, "session_rewound", ct).ConfigureAwait(false);
                MuxAssert.AreEqual("s-hub", rewound.GetProperty("sessionId").GetString(), "id");
                MuxAssert.AreEqual(2, rewound.GetProperty("messageCount").GetInt32(), "count");
                MuxAssert.AreEqual(5, rewound.GetProperty("removedCount").GetInt32(), "removed");
                MuxAssert.IsTrue(rewound.GetProperty("filesRestored").GetBoolean(), "files");
                await ReceiveEventAsync(viewer, "transcript_changed", ct).ConfigureAwait(false);
            }));
            add("HubScopesRewound", "A session_rewound for another session is not sent to this session's viewer", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                string ws = baseUrl.Replace("http://", "ws://") + "/v3.0/ws";
                using ClientWebSocket viewer = new ClientWebSocket();
                await Test.Shared.Support.TestWebSockets.Bearer(viewer, ApiKey).ConnectAsync(new Uri(ws), ct).ConfigureAwait(false);
                await ReceiveAsync(viewer, ct).ConfigureAwait(false);
                await SendAsync(viewer, "{\"action\":\"subscribe\",\"sessionId\":\"mine\"}", ct).ConfigureAwait(false);
                await Task.Delay(250, ct).ConfigureAwait(false);
                runs.NotifySessionRewound(new SessionRewoundNotice { SessionId = "other", MessageCount = 1 });
                runs.NotifySessionRewound(new SessionRewoundNotice { SessionId = "mine", MessageCount = 7 });
                JsonElement rewound = await ReceiveEventAsync(viewer, "session_rewound", ct).ConfigureAwait(false);
                MuxAssert.AreEqual("mine", rewound.GetProperty("sessionId").GetString(), "only mine");
                MuxAssert.AreEqual(7, rewound.GetProperty("messageCount").GetInt32(), "my count");
            }));
            add("MirrorRaisesRewound", "SessionMirrorClient raises SessionRewound and TranscriptChanged for another surface's rewind", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                TaskCompletionSource<SessionRewoundNotice> rewound = new TaskCompletionSource<SessionRewoundNotice>(TaskCreationOptions.RunContinuationsAsynchronously);
                TaskCompletionSource<bool> changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                await using SessionMirrorClient consumer = new SessionMirrorClient(baseUrl, ApiKey);
                consumer.SessionRewound += n => rewound.TrySetResult(n);
                consumer.TranscriptChanged += () => changed.TrySetResult(true);
                await consumer.StartAsync("s-mirror", ct).ConfigureAwait(false);
                await Task.Delay(250, ct).ConfigureAwait(false);

                await using SessionMirrorClient producer = new SessionMirrorClient(baseUrl, ApiKey);
                await producer.StartAsync("s-mirror", ct).ConfigureAwait(false);
                await Task.Delay(250, ct).ConfigureAwait(false);
                await producer.NotifySessionRewoundAsync(new SessionRewoundNotice { SessionId = "s-mirror", MessageCount = 3, RemovedCount = 4, FilesRestored = false }, ct).ConfigureAwait(false);

                SessionRewoundNotice notice = await rewound.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                MuxAssert.AreEqual("s-mirror", notice.SessionId, "id");
                MuxAssert.AreEqual(3, notice.MessageCount, "count");
                MuxAssert.AreEqual(4, notice.RemovedCount, "removed");
                MuxAssert.IsFalse(notice.FilesRestored, "files");
                await changed.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            }));
            add("MirrorNotifyWithoutConnection", "Notifying a rewind through a mirror that never connected is a quiet no-op", async (CancellationToken ct) =>
            {
                await using SessionMirrorClient mirror = new SessionMirrorClient("http://127.0.0.1:1", ApiKey);
                await mirror.NotifySessionRewoundAsync(new SessionRewoundNotice { SessionId = "x" }, ct).ConfigureAwait(false);
            });
        }

        #endregion

        #region Private-Methods

        private static async Task WithStoreAsync(Func<SessionStore, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-rewind-store-" + Guid.NewGuid().ToString("N"));
            try
            {
                await body(new SessionStore(dir)).ConfigureAwait(false);
            }
            finally
            {
                TryDelete(dir);
            }
        }

        private static async Task SendAsync(ClientWebSocket ws, string text, CancellationToken ct)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }

        private static async Task<string> ReceiveAsync(ClientWebSocket ws, CancellationToken ct)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            byte[] buffer = new byte[16384];
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                WebSocketReceiveResult result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close) return sb.ToString();
                sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                if (result.EndOfMessage) return sb.ToString();
            }
        }

        private static async Task<JsonElement> ReceiveEventAsync(ClientWebSocket ws, string eventType, CancellationToken ct)
        {
            for (int i = 0; i < 20; i++)
            {
                string text = await ReceiveAsync(ws, ct).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("eventType", out JsonElement type) && type.GetString() == eventType)
                {
                    return doc.RootElement.Clone();
                }
            }

            throw new TimeoutException("No " + eventType + " frame arrived.");
        }

        #endregion
    }
}
