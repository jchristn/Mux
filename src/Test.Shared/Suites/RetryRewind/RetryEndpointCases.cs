namespace Test.Shared.Suites.RetryRewind
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using static Test.Shared.Suites.RetryRewind.RetryTestSupport;

    /// <summary>
    /// <c>POST /v3.0/api/sessions/{id}/retry</c> against a real server on a loopback port: every status, the saved
    /// transcript, the response shape, the viewer notification, and the git and non-git cases.
    /// </summary>
    public static class RetryEndpointCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("RestRetryRewinds", "The endpoint cuts the last turn, saves it, notifies viewers, and returns the prompt and shorter messages", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                await SaveSessionAsync(store, "rs1", TwoTurns(), string.Empty).ConfigureAwait(false);
                List<SessionRewoundNotice> notices = new List<SessionRewoundNotice>();
                runs.AddRewindListener(n => { lock (notices) notices.Add(n); });

                HttpResponseMessage response = await PostAsync(http, baseUrl, "rs1", "{}", ct).ConfigureAwait(false);
                string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.OK, response.StatusCode, "200: " + text);
                using JsonDocument doc = JsonDocument.Parse(text);
                JsonElement root = doc.RootElement;
                MuxAssert.AreEqual("rs1", root.GetProperty("sessionId").GetString(), "id");
                MuxAssert.AreEqual("two", root.GetProperty("prompt").GetString(), "prompt");
                MuxAssert.AreEqual("two", root.GetProperty("originalPrompt").GetString(), "original");
                MuxAssert.AreEqual(4, root.GetProperty("messagesBefore").GetInt32(), "before");
                MuxAssert.AreEqual(2, root.GetProperty("messagesAfter").GetInt32(), "after");
                MuxAssert.AreEqual(2, root.GetProperty("removedCount").GetInt32(), "removed");
                MuxAssert.IsFalse(root.GetProperty("isRepository").GetBoolean(), "no repo");
                MuxAssert.IsFalse(root.GetProperty("filesRestored").GetBoolean(), "no files");
                MuxAssert.IsFalse(root.GetProperty("filesSkipped").GetBoolean(), "not skipped");
                JsonElement messages = root.GetProperty("messages");
                MuxAssert.AreEqual(2, messages.GetArrayLength(), "messages");
                MuxAssert.AreEqual("user", messages[0].GetProperty("role").GetString(), "role");
                MuxAssert.AreEqual("one", messages[0].GetProperty("content").GetString(), "content");

                SessionSnapshot saved = (await store.LoadAsync("rs1", ct).ConfigureAwait(false))!;
                MuxAssert.AreEqual("user:one|assistant:a1", Describe(saved.ConversationHistory), "saved");
                MuxAssert.AreEqual("Retry test", saved.Title, "title kept");
                await WaitUntilAsync(() => { lock (notices) return notices.Count == 1; }, "rewind notice").ConfigureAwait(false);
                MuxAssert.AreEqual(2, notices[0].MessageCount, "notice count");
                MuxAssert.AreEqual(2, notices[0].RemovedCount, "notice removed");
            }));
            add("RestRetryEditedPrompt", "An edited prompt in the body is returned as the prompt; the original is still reported", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                await SaveSessionAsync(store, "rs2", TwoTurns(), string.Empty).ConfigureAwait(false);
                HttpResponseMessage response = await PostAsync(http, baseUrl, "rs2", "{\"prompt\":\"  two, better \"}", ct).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                MuxAssert.AreEqual("two, better", doc.RootElement.GetProperty("prompt").GetString(), "edited");
                MuxAssert.AreEqual("two", doc.RootElement.GetProperty("originalPrompt").GetString(), "original");
            }));
            add("RestRetryEmptyBody", "An empty body and a null prompt both rerun the last prompt", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                await SaveSessionAsync(store, "rs3", TwoTurns(), string.Empty).ConfigureAwait(false);
                await SaveSessionAsync(store, "rs3b", TwoTurns(), string.Empty).ConfigureAwait(false);
                HttpResponseMessage empty = await PostAsync(http, baseUrl, "rs3", string.Empty, ct).ConfigureAwait(false);
                HttpResponseMessage nulled = await PostAsync(http, baseUrl, "rs3b", "{\"prompt\":null}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.OK, empty.StatusCode, "empty body");
                MuxAssert.AreEqual(HttpStatusCode.OK, nulled.StatusCode, "null prompt");
                MuxAssert.Contains("\"prompt\":\"two\"", await nulled.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "reran");
                await SaveSessionAsync(store, "rs3c", TwoTurns(), string.Empty).ConfigureAwait(false);
                await SaveSessionAsync(store, "rs3d", TwoTurns(), string.Empty).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.OK, (await PostAsync(http, baseUrl, "rs3c", "{\"restoreFiles\":null}", ct).ConfigureAwait(false)).StatusCode, "null restoreFiles");
                MuxAssert.AreEqual(HttpStatusCode.OK, (await PostAsync(http, baseUrl, "rs3d", "{\"restoreFiles\":false}", ct).ConfigureAwait(false)).StatusCode, "false restoreFiles");
            }));
            add("RestRetryTwiceWalksBack", "Two retries in a row walk back two turns", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                await SaveSessionAsync(store, "rs4", TwoTurns(), string.Empty).ConfigureAwait(false);
                await PostAsync(http, baseUrl, "rs4", "{}", ct).ConfigureAwait(false);
                HttpResponseMessage second = await PostAsync(http, baseUrl, "rs4", "{}", ct).ConfigureAwait(false);
                MuxAssert.Contains("\"prompt\":\"one\"", await second.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "first turn");
                MuxAssert.AreEqual(0, (await store.LoadAsync("rs4", ct).ConfigureAwait(false))!.ConversationHistory.Count, "empty");
                HttpResponseMessage third = await PostAsync(http, baseUrl, "rs4", "{}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.Conflict, third.StatusCode, "nothing left");
            }));
            add("RestRetryUnknown404", "An unknown session is 404", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                HttpResponseMessage response = await PostAsync(http, baseUrl, "nope", "{}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.NotFound, response.StatusCode, "404");
                MuxAssert.Contains("NotFound", await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "code");
            }));
            add("RestRetryBadJson400", "A body that is not JSON is 400 and changes nothing", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                await SaveSessionAsync(store, "rs5", TwoTurns(), string.Empty).ConfigureAwait(false);
                HttpResponseMessage response = await PostAsync(http, baseUrl, "rs5", "{not json", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, "400");
                MuxAssert.AreEqual(4, (await store.LoadAsync("rs5", ct).ConfigureAwait(false))!.ConversationHistory.Count, "unchanged");
            }));
            add("RestRetryNothing409", "A conversation with no typed prompt is 409 and changes nothing", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                List<ConversationMessage> onlyNotices = new List<ConversationMessage> { Assistant("hello"), User("feedback", ConversationMessageOrigins.Verify) };
                await SaveSessionAsync(store, "rs6", onlyNotices, string.Empty).ConfigureAwait(false);
                HttpResponseMessage response = await PostAsync(http, baseUrl, "rs6", "{}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.Conflict, response.StatusCode, "409");
                MuxAssert.Contains("no turn to retry", await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "message");
                MuxAssert.AreEqual(2, (await store.LoadAsync("rs6", ct).ConfigureAwait(false))!.ConversationHistory.Count, "unchanged");
            }));
            add("RestRetryRunning409", "A retry while a run for the session is in flight is 409; once it ends the retry works", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                await SaveSessionAsync(store, "rs7", TwoTurns(), string.Empty).ConfigureAwait(false);
                RunHandle handle = runs.Create("run-rs7", "rs7", "ep", "model", CancellationToken.None);
                HttpResponseMessage busy = await PostAsync(http, baseUrl, "rs7", "{}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.Conflict, busy.StatusCode, "409 while running");
                MuxAssert.Contains("in progress", await busy.Content.ReadAsStringAsync(ct).ConfigureAwait(false), "message");
                MuxAssert.AreEqual(4, (await store.LoadAsync("rs7", ct).ConfigureAwait(false))!.ConversationHistory.Count, "unchanged");
                runs.Complete(handle.RunId, RunStatusEnum.Completed);
                HttpResponseMessage after = await PostAsync(http, baseUrl, "rs7", "{}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.OK, after.StatusCode, "200 after the run");
            }));
            add("RestRetryNeedsAuth", "The endpoint requires the API key", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                await SaveSessionAsync(store, "rs8", TwoTurns(), string.Empty).ConfigureAwait(false);
                using HttpClient anonymous = new HttpClient();
                HttpResponseMessage response = await anonymous.PostAsync(baseUrl + "/v3.0/api/sessions/rs8/retry", new StringContent("{}", Encoding.UTF8, "application/json"), ct).ConfigureAwait(false);
                MuxAssert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, "401");
                MuxAssert.AreEqual(4, (await store.LoadAsync("rs8", ct).ConfigureAwait(false))!.ConversationHistory.Count, "unchanged");
            }));
            add("RestRetryOriginTurn", "The endpoint keeps a verify hand-back inside the cut turn and returns origin on kept messages", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                List<ConversationMessage> history = new List<ConversationMessage> { User("one"), Assistant("a1"), User("fb", ConversationMessageOrigins.StopHook), Assistant("ok"), User("two"), Assistant("a2"), User("fb2", ConversationMessageOrigins.Verify), Assistant("fixed") };
                await SaveSessionAsync(store, "rs9", history, string.Empty).ConfigureAwait(false);
                HttpResponseMessage response = await PostAsync(http, baseUrl, "rs9", "{}", ct).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                MuxAssert.AreEqual("two", doc.RootElement.GetProperty("prompt").GetString(), "typed prompt");
                MuxAssert.AreEqual(4, doc.RootElement.GetProperty("messagesAfter").GetInt32(), "cut before two");
                MuxAssert.AreEqual("stop_hook", doc.RootElement.GetProperty("messages")[2].GetProperty("origin").GetString(), "origin returned");
            }));
            add("RestRetryGitRepository", "In a git working directory the endpoint reports a repository and leaves files alone without a checkpoint", (CancellationToken ct) => InDirectoryAsync(true, dir => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                SetWork(dir, "user edit");
                await SaveSessionAsync(store, "rs10", TwoTurns(), dir).ConfigureAwait(false);
                HttpResponseMessage response = await PostAsync(http, baseUrl, "rs10", "{}", ct).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                MuxAssert.IsTrue(doc.RootElement.GetProperty("isRepository").GetBoolean(), "repository");
                MuxAssert.IsFalse(doc.RootElement.GetProperty("filesRestored").GetBoolean(), "nothing to restore");
                MuxAssert.AreEqual("user edit", Work(dir), "files untouched");
            })));
            add("RestRetryInOpenApi", "The OpenAPI document lists retrySession with its request and result schemas", (CancellationToken ct) => WithServerAsync(async (baseUrl, http, store, runs) =>
            {
                string openApi = await http.GetStringAsync(baseUrl + "/openapi.json", ct).ConfigureAwait(false);
                MuxAssert.Contains("\"retrySession\"", openApi, "operation id");
                MuxAssert.Contains("/v3.0/api/sessions/{id}/retry", openApi, "path");
                MuxAssert.Contains("SessionRetryRequest", openApi, "request schema");
                MuxAssert.Contains("SessionRetryResult", openApi, "result schema");
            }));
        }

        #endregion

        #region Private-Methods

        private static Task<HttpResponseMessage> PostAsync(HttpClient http, string baseUrl, string id, string body, CancellationToken ct)
        {
            return http.PostAsync(baseUrl + "/v3.0/api/sessions/" + id + "/retry", new StringContent(body, Encoding.UTF8, "application/json"), ct);
        }

        #endregion
    }
}
