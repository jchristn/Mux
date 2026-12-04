namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Interaction;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// Touchstone suite for the <c>ask_user</c> kinds (P4.5): the tool schema offers <c>kind</c>, a <c>confirm</c>
    /// question gets the options Yes and No and rejects options or <c>multi_select</c>, an unknown kind is rejected,
    /// the tool result carries <c>confirmed</c>, the no-user answer for a yes/no question, the run's <c>ask_user</c>
    /// frame and pending-question snapshot carry the kind, and the terminal prompt answers with y, n, and o.
    /// Positive and negative cases throughout.
    /// </summary>
    public static class AskUserConfirmSuite
    {
        #region Private-Members

        private const string SuiteId = "AskUserConfirm";

        private const string Confirm = "{\"question\":\"Delete the build cache?\",\"kind\":\"confirm\"}";

        private const string Choice = "{\"question\":\"Which database?\",\"options\":[\"Postgres\",\"SQLite\"]}";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the ask_user kind cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>();
            void Add(string id, string name, Func<CancellationToken, Task> body)
            {
                cases.Add(new TestCaseDescriptor(SuiteId, id, name, body));
            }

            Add("SchemaOffersKind", "The ask_user schema offers kind choice or confirm, requires only the question, and tells the model to use confirm for yes/no", (CancellationToken ct) =>
            {
                InteractionToolProvider provider = new InteractionToolProvider(null, null, false);
                ToolDefinition tool = provider.GetToolDefinitions()[0];
                string schema = JsonSerializer.Serialize(tool.ParametersSchema);
                using (JsonDocument document = JsonDocument.Parse(schema))
                {
                    JsonElement kind = document.RootElement.GetProperty("properties").GetProperty("kind");
                    MuxAssert.AreEqual("choice", kind.GetProperty("enum")[0].GetString(), "choice offered");
                    MuxAssert.AreEqual("confirm", kind.GetProperty("enum")[1].GetString(), "confirm offered");
                    MuxAssert.AreEqual(1, document.RootElement.GetProperty("required").GetArrayLength(), "only question is required");
                    MuxAssert.AreEqual("question", document.RootElement.GetProperty("required")[0].GetString(), "question required");
                }

                MuxAssert.Contains("yes/no or true/false", tool.Description, "description steers yes/no and true/false questions to confirm");
                MuxAssert.Contains("confirmed", tool.Description, "description names the result field");
                return Task.CompletedTask;
            });
            Add("ConfirmParses", "A confirm question gets the options Yes then No, single select, with or without an empty options array and in any case", (CancellationToken ct) =>
            {
                string[] valid = { Confirm, "{\"question\":\"Delete?\",\"kind\":\"CONFIRM\"}", "{\"question\":\"Delete?\",\"kind\":\"confirm\",\"options\":[],\"multi_select\":false}" };
                foreach (string text in valid)
                {
                    MuxAssert.IsTrue(InteractionToolProvider.TryParseAskUser(Json(text), out AskUserRequest request, out string error), "valid: " + text + " " + error);
                    MuxAssert.AreEqual(AskUserKindEnum.Confirm, request.Kind, "kind");
                    MuxAssert.AreEqual("confirm", request.KindName, "wire kind");
                    MuxAssert.AreEqual(2, request.Options.Count, "two options");
                    MuxAssert.AreEqual(AskUserRequest.YesLabel, request.Options[0].Label, "Yes first");
                    MuxAssert.AreEqual(AskUserRequest.NoLabel, request.Options[1].Label, "No second");
                    MuxAssert.IsFalse(request.MultiSelect, "single select");
                }

                MuxAssert.IsTrue(InteractionToolProvider.TryParseAskUser(Json(Choice), out AskUserRequest choice, out _), "missing kind is choice");
                MuxAssert.AreEqual(AskUserKindEnum.Choice, choice.Kind, "default kind");
                MuxAssert.AreEqual("choice", choice.KindName, "wire kind");
                MuxAssert.IsTrue(InteractionToolProvider.TryParseAskUser(Json(Choice.Replace("{", "{\"kind\":\"choice\",")), out AskUserRequest explicitChoice, out _), "explicit choice");
                MuxAssert.AreEqual(AskUserKindEnum.Choice, explicitChoice.Kind, "explicit choice kind");
                return Task.CompletedTask;
            });
            Add("ConfirmValidation", "confirm with multi_select or options, an unknown kind, and choice without options are rejected", (CancellationToken ct) =>
            {
                Dictionary<string, string> bad = new Dictionary<string, string>
                {
                    ["confirm with multi_select"] = "{\"question\":\"Delete?\",\"kind\":\"confirm\",\"multi_select\":true}",
                    ["confirm with options"] = "{\"question\":\"Delete?\",\"kind\":\"confirm\",\"options\":[\"Sure\",\"Nope\"]}",
                    ["confirm with options object"] = "{\"question\":\"Delete?\",\"kind\":\"confirm\",\"options\":{}}",
                    ["confirm blank question"] = "{\"question\":\" \",\"kind\":\"confirm\"}",
                    ["unknown kind"] = "{\"question\":\"Delete?\",\"kind\":\"maybe\",\"options\":[\"a\",\"b\"]}",
                    ["choice without options"] = "{\"question\":\"Delete?\",\"kind\":\"choice\"}"
                };
                foreach (KeyValuePair<string, string> pair in bad)
                {
                    MuxAssert.IsFalse(InteractionToolProvider.TryParseAskUser(Json(pair.Value), out _, out string error), pair.Key + " rejected");
                    MuxAssert.IsTrue(error.Length > 0, pair.Key + " explained");
                }

                InteractionToolProvider.TryParseAskUser(Json(bad["confirm with multi_select"]), out _, out string multiError);
                MuxAssert.Contains("multi_select", multiError, "names multi_select");
                InteractionToolProvider.TryParseAskUser(Json(bad["unknown kind"]), out _, out string kindError);
                MuxAssert.Contains("maybe", kindError, "names the bad kind");
                return Task.CompletedTask;
            });
            Add("ConfirmMultiSelectIsInvalidArguments", "Calling ask_user with confirm and multi_select true fails with invalid_arguments without asking", async (CancellationToken ct) =>
            {
                int asked = 0;
                InteractionToolProvider provider = new InteractionToolProvider((AskUserRequest r, CancellationToken t) => { asked++; return Task.FromResult(AskUserResponse.Choose("Yes")); }, null, false);
                ToolResult result = await provider.ExecuteAsync("ask_user", Json("{\"question\":\"Delete?\",\"kind\":\"confirm\",\"multi_select\":true}"), ".", ct).ConfigureAwait(false);
                MuxAssert.IsFalse(result.Success, "failed");
                MuxAssert.Contains("invalid_arguments", result.Content, "code");
                MuxAssert.AreEqual(0, asked, "the user was not asked");
            });
            Add("ConfirmResultShape", "Yes gives confirmed true, No gives confirmed false, typed text gives confirmed null, and choice results carry no confirmed", async (CancellationToken ct) =>
            {
                AskUserRequest? seen = null;
                using (JsonDocument yes = JsonDocument.Parse((await Ask(AskUserResponse.Choose("Yes"), Confirm, ct, (AskUserRequest r) => seen = r).ConfigureAwait(false)).Content))
                {
                    MuxAssert.IsTrue(yes.RootElement.GetProperty("answered").GetBoolean(), "answered");
                    MuxAssert.IsTrue(yes.RootElement.GetProperty("confirmed").GetBoolean(), "confirmed true");
                    MuxAssert.AreEqual("confirm", yes.RootElement.GetProperty("kind").GetString(), "kind in the result");
                    MuxAssert.AreEqual("Yes", yes.RootElement.GetProperty("answers")[0].GetString(), "answers beside confirmed");
                }

                MuxAssert.AreEqual(AskUserKindEnum.Confirm, seen!.Kind, "the surface sees the kind");
                using (JsonDocument no = JsonDocument.Parse((await Ask(AskUserResponse.Choose("no"), Confirm, ct, null).ConfigureAwait(false)).Content))
                {
                    MuxAssert.IsFalse(no.RootElement.GetProperty("confirmed").GetBoolean(), "confirmed false");
                    MuxAssert.AreEqual("No", no.RootElement.GetProperty("answers")[0].GetString(), "label normalized");
                }

                using (JsonDocument typed = JsonDocument.Parse((await Ask(AskUserResponse.Other("only on Fridays"), Confirm, ct, null).ConfigureAwait(false)).Content))
                {
                    MuxAssert.AreEqual(JsonValueKind.Null, typed.RootElement.GetProperty("confirmed").ValueKind, "typed answer leaves confirmed null");
                    MuxAssert.AreEqual("only on Fridays", typed.RootElement.GetProperty("other").GetString(), "typed text kept");
                }

                using (JsonDocument both = JsonDocument.Parse((await Ask(AskUserResponse.Choose("No", "Yes"), Confirm, ct, null).ConfigureAwait(false)).Content))
                {
                    MuxAssert.IsFalse(both.RootElement.GetProperty("confirmed").GetBoolean(), "the first label wins");
                    MuxAssert.AreEqual(1, both.RootElement.GetProperty("answers").GetArrayLength(), "single answer");
                }

                ToolResult dismissed = await Ask(AskUserResponse.Dismiss(), Confirm, ct, null).ConfigureAwait(false);
                MuxAssert.Contains("\"dismissed\":true", dismissed.Content, "dismissal unchanged");
                ToolResult choice = await Ask(AskUserResponse.Choose("SQLite"), Choice, ct, null).ConfigureAwait(false);
                MuxAssert.IsFalse(choice.Content.Contains("confirmed", StringComparison.Ordinal), "choice results carry no confirmed");
            });
            Add("ConfirmNoUser", "Without a user (mux print) a yes/no question tells the model to take the safer choice", async (CancellationToken ct) =>
            {
                InteractionToolProvider provider = new InteractionToolProvider(null, null, false);
                ToolResult result = await provider.ExecuteAsync("ask_user", Json(Confirm), ".", ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.Success, "succeeds");
                MuxAssert.Contains("\"answered\":false", result.Content, "not answered");
                MuxAssert.Contains("safer choice", result.Content, "confirm default message");
                ToolResult choice = await provider.ExecuteAsync("ask_user", Json(Choice), ".", ct).ConfigureAwait(false);
                MuxAssert.Contains("choose a sensible default", choice.Content, "choice keeps the old message");
            });
            Add("RunFrameAndPendingQuestions", "The run's ask_user frame carries kind and the Yes/No options, and the pending-question snapshot tracks it until answered", (CancellationToken ct) =>
            {
                using (RunHandle handle = new RunHandle("run-k", "sess-k", "ep", "m", CancellationToken.None))
                {
                    AskUserRequest choice = new AskUserRequest { Question = "Pick" };
                    choice.Options.Add(new AskUserOption { Label = "A" });
                    choice.Options.Add(new AskUserOption { Label = "B" });
                    handle.RegisterQuestion("q_choice", choice, 900);
                    handle.RegisterQuestion("q_confirm", AskUserRequest.Confirm("Delete?"), 900);
                    RunSubscription subscription = handle.Subscribe();
                    List<JsonElement> frames = new List<JsonElement>();
                    foreach (string frame in subscription.Replay)
                    {
                        using (JsonDocument document = JsonDocument.Parse(frame))
                        {
                            if (document.RootElement.GetProperty("eventType").GetString() == "ask_user") frames.Add(document.RootElement.Clone());
                        }
                    }

                    handle.Unsubscribe(subscription);
                    MuxAssert.AreEqual(2, frames.Count, "two question frames");
                    MuxAssert.AreEqual("choice", frames[0].GetProperty("kind").GetString(), "choice frame kind");
                    MuxAssert.AreEqual("confirm", frames[1].GetProperty("kind").GetString(), "confirm frame kind");
                    MuxAssert.AreEqual("Yes", frames[1].GetProperty("options")[0].GetProperty("label").GetString(), "Yes option on the wire");
                    MuxAssert.AreEqual("No", frames[1].GetProperty("options")[1].GetProperty("label").GetString(), "No option on the wire");
                    MuxAssert.IsFalse(frames[1].GetProperty("multiSelect").GetBoolean(), "single select");

                    IReadOnlyList<PendingQuestion> pending = handle.PendingQuestions;
                    MuxAssert.AreEqual(2, pending.Count, "both pending");
                    MuxAssert.IsTrue(pending[0].RegisteredUtc <= pending[1].RegisteredUtc, "oldest first");
                    MuxAssert.IsTrue(handle.ResolveQuestion("q_confirm", AskUserResponse.Choose("Yes")), "answered");
                    MuxAssert.AreEqual(1, handle.PendingQuestions.Count, "the answered question leaves the snapshot");
                    MuxAssert.AreEqual("q_choice", handle.PendingQuestions[0].QuestionId, "the other stays");
                    MuxAssert.IsTrue(handle.ResolveQuestion("q_choice", null), "dismissed");
                    MuxAssert.AreEqual(0, handle.PendingQuestions.Count, "empty");
                }

                return Task.CompletedTask;
            });
            Add("TerminalConfirmKeys", "The terminal shows a yes/no question with a y/n hint; y answers Yes, n answers No, o types an answer, Escape dismisses", async (CancellationToken ct) =>
            {
                HeadlessBackend backend = new HeadlessBackend(160, 40);
                await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                using (MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.Ask))
                {
                    AskUserRequest request = AskUserRequest.Confirm("Delete the build cache?");
                    AskUserResponse yes = await Drive(app, backend, request, new[] { "y" }, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("Yes", string.Join(",", yes.Selected), "y answers Yes");
                    AskUserResponse no = await Drive(app, backend, request, new[] { "N" }, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("No", string.Join(",", no.Selected), "N answers No");
                    AskUserResponse arrows = await Drive(app, backend, request, new[] { "\u001b[B\r" }, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("No", string.Join(",", arrows.Selected), "arrow keys still work");
                    AskUserResponse typed = await Drive(app, backend, request, new[] { "o", "after lunch\r" }, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("after lunch", typed.OtherText, "o types an answer");
                    MuxAssert.AreEqual(0, typed.Selected.Count, "no option");
                    AskUserResponse escaped = await Drive(app, backend, request, new[] { "\u001b", "" }, ct).ConfigureAwait(false);
                    MuxAssert.IsTrue(escaped.Dismissed, "Escape dismisses");
                    MuxAssert.Contains("? Delete the build cache?", string.Join("\n", app.TranscriptSnapshot()), "question echoed");
                }
            });

            return new TestSuiteDescriptor(SuiteId, "ask_user kinds: schema, confirm validation and result, run frame, terminal y/n", cases);
        }

        #endregion

        #region Private-Methods

        private static async Task<AskUserResponse> Drive(MuxTuiApp app, HeadlessBackend backend, AskUserRequest request, string[] inputs, CancellationToken ct)
        {
            Task<AskUserResponse> pending = app.AskUserAsync(request, CancellationToken.None);
            foreach (string input in inputs)
            {
                await Task.Delay(50, ct).ConfigureAwait(false);
                backend.FeedInput(input);
                app.PumpInputOnce();
            }

            return await pending.WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        }

        private static Task<ToolResult> Ask(AskUserResponse answer, string arguments, CancellationToken ct, Action<AskUserRequest>? seen)
        {
            InteractionToolProvider provider = new InteractionToolProvider((AskUserRequest r, CancellationToken t) => { seen?.Invoke(r); return Task.FromResult(answer); }, null, false);
            return provider.ExecuteAsync("ask_user", Json(arguments), ".", ct);
        }

        private static JsonElement Json(string text)
        {
            using (JsonDocument document = JsonDocument.Parse(text))
            {
                return document.RootElement.Clone();
            }
        }

        private static async IAsyncEnumerable<AgentEvent> EchoRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new AssistantTextEvent { Text = "Echo: " + prompt };
            yield return new RunCompletedEvent { RunId = Guid.NewGuid().ToString("N"), Status = "completed", IterationsCompleted = 1, DurationMs = 1 };
        }

        #endregion
    }
}
