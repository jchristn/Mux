namespace Test.Shared.Suites.Steering
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Commands;
    using Mux.Core.Agent;
    using Mux.Core.Conversation;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Keybindings;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Desktop.Services;
    using Mux.Localization;
    using Mux.Server.Routes;
    using Test.Shared.Support;
    using TUIKit.Input;
    using WatsonWebserver.Core;

    /// <summary>
    /// Surface cases: the event envelope, projections, the desktop history, the TUI key and catalog, the mirror,
    /// translations, and a parity guard that every interactive run builder passes an inbox.
    /// </summary>
    public static class SteeringSurfaceCases
    {
        #region Private-Members

        private static readonly string[] _TuiShellKeys = new string[]
        {
            "tui.events.steered", "tui.steer.usage", "tui.steer.tooLong", "tui.steer.sent", "tui.steer.full",
            "tui.steer.undelivered_other", "tui.sidebar.statusSteering_other"
        };

        private static readonly string[] _DesktopKeys = new string[]
        {
            "main.steered", "main.steerSent", "main.steerFull", "main.sendNow", "main.sendNow.tip", "main.sendNowWaiting"
        };

        private static readonly string[] _VsCodeKeys = new string[]
        {
            "vscode.sendNow", "vscode.sendNowTip", "vscode.sentDuringTheTurn", "vscode.sentIntoTheRunningTurn",
            "vscode.theTurnEndedFirst", "vscode.couldNotSendIntoTheRunningTurn"
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            addSync("EnvelopeRunSteered", "run_steered serializes every field, redacts secrets, and has a stable wire name", () =>
            {
                DateTime received = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
                RunSteeredEvent steered = new RunSteeredEvent { SteeringId = "str_1", Text = "use the v2 client", Source = "rest", Iteration = 3, ReceivedUtc = received };
                using (JsonDocument doc = JsonDocument.Parse(AgentEventSerializer.ToEnvelopeLine(steered)))
                {
                    JsonElement root = doc.RootElement;
                    MuxAssert.AreEqual("run_steered", root.GetProperty("eventType").GetString(), "event type");
                    MuxAssert.AreEqual("str_1", root.GetProperty("steeringId").GetString(), "steering id");
                    MuxAssert.AreEqual("use the v2 client", root.GetProperty("text").GetString(), "text");
                    MuxAssert.AreEqual("rest", root.GetProperty("source").GetString(), "source");
                    MuxAssert.AreEqual(3, root.GetProperty("iteration").GetInt32(), "iteration");
                    MuxAssert.AreEqual(received, root.GetProperty("receivedUtc").GetDateTime().ToUniversalTime(), "received");
                }

                string secret = AgentEventSerializer.ToEnvelopeLine(new RunSteeredEvent { Text = "token sk-abc123secret leaked" });
                MuxAssert.DoesNotContain("sk-abc123secret", secret, "secret redacted");
                MuxAssert.Contains("leaked", secret, "the rest of the text kept");
                MuxAssert.AreEqual(AgentEventTypeEnum.RunSteered, new RunSteeredEvent().EventType, "event type enum");
                System.Reflection.FieldInfo field = typeof(AgentEventTypeEnum).GetField(nameof(AgentEventTypeEnum.RunSteered))!;
                System.Runtime.Serialization.EnumMemberAttribute? member = (System.Runtime.Serialization.EnumMemberAttribute?)Attribute.GetCustomAttribute(field, typeof(System.Runtime.Serialization.EnumMemberAttribute));
                MuxAssert.AreEqual("run_steered", member?.Value, "enum member wire name");
            });
            addSync("UndeliveredSseEvent", "steering_undelivered carries the run id and each message in order", () =>
            {
                List<SteeringMessage> messages = new List<SteeringMessage> { new SteeringMessage("first", "rest"), new SteeringMessage("second", "websocket") };
                ServerSentEvent sse = ChatEventMapper.ToSteeringUndeliveredEvent("run_5", messages);
                MuxAssert.AreEqual("steering_undelivered", sse.Event, "event name");
                using (JsonDocument doc = JsonDocument.Parse(sse.Data))
                {
                    MuxAssert.AreEqual("steering_undelivered", doc.RootElement.GetProperty("eventType").GetString(), "event type");
                    MuxAssert.AreEqual("run_5", doc.RootElement.GetProperty("runId").GetString(), "run id");
                    JsonElement list = doc.RootElement.GetProperty("messages");
                    MuxAssert.AreEqual(2, list.GetArrayLength(), "two");
                    MuxAssert.AreEqual("first", list[0].GetProperty("text").GetString(), "first");
                    MuxAssert.AreEqual(messages[1].Id, list[1].GetProperty("steeringId").GetString(), "second id");
                }
            });
            addSync("ProjectionCollectsSteered", "TurnProjection collects run_steered events in order; the run hub accepts them", () =>
            {
                TurnProjection projection = new TurnProjection();
                projection.Apply(new AssistantTextEvent { Text = "before " });
                projection.Apply(new RunSteeredEvent { Text = "s1" });
                projection.Apply(new RunSteeredEvent { Text = "s2" });
                projection.Apply(new AssistantTextEvent { Text = "after" });
                MuxAssert.AreEqual("s1,s2", string.Join(",", projection.Steered.Select((RunSteeredEvent e) => e.Text)), "steered");
                MuxAssert.AreEqual("before after", projection.AssistantText, "text unaffected");
                using (RunRegistry runs = new RunRegistry())
                {
                    RunHandle handle = runs.Create("r", "s", "e", "m", CancellationToken.None);
                    handle.ApplyEvent(new RunSteeredEvent { Text = "hub" });
                    MuxAssert.IsFalse(handle.IsTerminal, "still running");
                }
            });
            add("DesktopHistoryKeepsSteering", "The desktop conversation keeps steering between the prompt and the answer", async (CancellationToken ct) =>
            {
                List<AgentEvent> events = new List<AgentEvent>
                {
                    new AssistantTextEvent { Text = "Working. " },
                    new RunSteeredEvent { Text = "use v2", Source = "desktop", Iteration = 2 },
                    new AssistantTextEvent { Text = "Done with v2." },
                    new RunCompletedEvent { Status = "completed" }
                };
                ConversationService service = new ConversationService(new ListTurnRunner(events), null);
                TurnProjection projection = await service.RunTurnAsync("fix it", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(1, projection.Steered.Count, "projection");
                MuxAssert.AreEqual("fix it|use v2|Working. Done with v2.", string.Join("|", service.History.Select((ConversationMessage m) => m.Content)), "history order");
                MuxAssert.AreEqual("False,True,False", string.Join(",", service.History.Select((ConversationMessage m) => m.Steering)), "flags");

                ConversationService cancelled = new ConversationService(new ListTurnRunner(events, true), null);
                await cancelled.RunTurnAsync("stop me", ct).ConfigureAwait(false);
                MuxAssert.IsFalse(cancelled.History.Any((ConversationMessage m) => m.Steering), "a cancelled turn keeps no steering");
            });
            addSync("JobAndMergeKeepFlag", "A job's copied history and the session merge keep the steering flag", () =>
            {
                List<ConversationMessage> history = new List<ConversationMessage>
                {
                    new ConversationMessage { Role = RoleEnum.User, Content = "p" },
                    SteeringDelivery.ToConversationMessage("s"),
                    new ConversationMessage { Role = RoleEnum.Assistant, Content = "a" }
                };
                Job job = new Job("j1", "sess", "t", "next", ApprovalPolicyEnum.AutoApprove, history);
                MuxAssert.AreEqual("False,True,False", string.Join(",", job.ConversationHistory.Select((ConversationMessage m) => m.Steering)), "job copy");
                MuxAssert.IsFalse(ReferenceEquals(history[1], job.ConversationHistory[1]), "copied, not shared");
                MuxAssert.IsNotNull(job.Steering, "every job has an inbox");
                MuxAssert.IsFalse(job.Steering.IsClosed, "open");

                List<ConversationMessage> incoming = history.Select((ConversationMessage m) => new ConversationMessage { Role = m.Role, Content = m.Content }).ToList();
                incoming.Add(new ConversationMessage { Role = RoleEnum.User, Content = "more" });
                List<ConversationMessage> merged = SessionMergePolicy.Reconcile(history, incoming);
                MuxAssert.AreEqual(4, merged.Count, "merged length");
                MuxAssert.IsTrue(merged[1].Steering, "a surface that dropped the flag does not erase it");
                MuxAssert.IsFalse(merged[0].Steering || merged[2].Steering || merged[3].Steering, "others unmarked");
            });
            addSync("TuiTakeUndelivered", "The terminal takes a job's undelivered steering in order and closes its inbox", () =>
            {
                Job job = new Job("j2", "sess", "t", "p", ApprovalPolicyEnum.AutoApprove, null);
                job.Steering.TryPost("late-1", "tui", out _);
                job.Steering.TryPost("late-2", "tui", out _);
                List<string> taken = TuiSteering.TakeUndelivered(job);
                MuxAssert.AreEqual("late-1,late-2", string.Join(",", taken), "in order");
                MuxAssert.IsTrue(job.Steering.IsClosed, "closed");
                MuxAssert.AreEqual(0, TuiSteering.TakeUndelivered(job).Count, "only once");
                MuxAssert.AreEqual(0, TuiSteering.TakeUndelivered(null).Count, "no job");
            });
            addSync("KeybindingCtrlEnter", "mux.steer is Ctrl+Enter by default, rebindable, and unbindable; plain Enter never steers", () =>
            {
                KeybindingCommand? command = KeybindingCatalog.Find("mux.steer");
                MuxAssert.IsNotNull(command, "listed in the keybindings catalog");
                MuxAssert.AreEqual("ctrl+enter", command!.DefaultChord, "default chord");
                MuxAssert.AreEqual(TuiSteerKey.DefaultChord, command.DefaultChord, "the terminal uses the same default");
                MuxAssert.AreEqual(TuiSteerKey.CommandId, command.Id, "same id");

                KeyEvent ctrlEnter = KeyEvent.Special(KeyCode.Enter, KeyModifiers.Ctrl);
                KeyEvent enter = KeyEvent.Special(KeyCode.Enter, KeyModifiers.None);
                KeyEvent shiftEnter = KeyEvent.Special(KeyCode.Enter, KeyModifiers.Shift);
                MuxCommandCatalog catalog = new MuxCommandCatalog();
                catalog.Add(new CommandDescriptor(TuiSteerKey.CommandId, "steer", TuiSteerKey.DefaultChord, () => { }));
                MuxAssert.IsTrue(TuiSteerKey.Matches(catalog, ctrlEnter), "ctrl+enter steers");
                MuxAssert.IsFalse(TuiSteerKey.Matches(catalog, enter), "enter queues");
                MuxAssert.IsFalse(TuiSteerKey.Matches(catalog, shiftEnter), "shift+enter is a newline");

                catalog.ApplyOverrides(new Dictionary<string, string?> { [TuiSteerKey.CommandId] = "alt+s" });
                MuxAssert.IsTrue(TuiSteerKey.Matches(catalog, KeyEvent.Char('s', KeyModifiers.Alt)), "rebound chord steers");
                MuxAssert.IsFalse(TuiSteerKey.Matches(catalog, ctrlEnter), "old chord no longer steers");

                catalog.ApplyOverrides(new Dictionary<string, string?> { [TuiSteerKey.CommandId] = null });
                MuxAssert.IsFalse(TuiSteerKey.Matches(catalog, ctrlEnter), "unbound never steers");
                MuxAssert.IsFalse(TuiSteerKey.Matches(null, ctrlEnter), "no catalog never steers");
                MuxAssert.IsFalse(TuiSteerKey.Matches(new MuxCommandCatalog(), ctrlEnter), "missing command never steers");
            });
            addSync("TuiCatalogRegistersSteer", "The terminal catalog registers mux.steer with /steer and /now and checks the key before submit", () =>
            {
                string builder = RepositoryRoot.ReadText("src/Mux.Cli/App/TuiCommandCatalogBuilder.cs");
                MuxAssert.Contains("TuiSteerKey.CommandId", builder, "registered by id");
                MuxAssert.Contains("\"steer\", \"now\"", builder, "slash aliases");
                string composer = RepositoryRoot.ReadText("src/Mux.Cli/App/TuiComposerController.cs");
                int filter = composer.IndexOf("internal bool OnKeyFilter", StringComparison.Ordinal);
                int steerCheck = composer.IndexOf("TuiSteerKey.Matches", StringComparison.Ordinal);
                int resolve = composer.IndexOf("_SubmitResolver.Resolve(key)", StringComparison.Ordinal);
                MuxAssert.IsTrue(filter >= 0 && steerCheck > filter && steerCheck < resolve, "the steer key is checked in the key filter before Enter is resolved");
            });
            addSync("MirrorShowsSteering", "mux mirror prints a run_steered frame as a steering line", () =>
            {
                TextWriter original = Console.Out;
                StringWriter captured = new StringWriter();
                try
                {
                    Console.SetOut(captured);
                    MirrorCommand mirror = new MirrorCommand();
                    bool stop = mirror.RenderFrame("{\"eventType\":\"run_steered\",\"text\":\"use the v2 client\",\"steeringId\":\"str_1\"}");
                    MuxAssert.IsFalse(stop, "a steering frame does not end the mirror");
                }
                finally
                {
                    Console.SetOut(original);
                }

                MuxAssert.Contains(Loc.T("tui.events.steered", "use the v2 client"), captured.ToString(), "steering line");
            });
            addSync("TranslationsPresent", "Every steering string exists in all 12 locales and is translated", () =>
            {
                string root = RepositoryRoot.Combine("src/Mux.Localization/Catalog");
                Dictionary<string, string> english = Strings(Path.Combine(root, "en"));
                List<string> missing = new List<string>();
                List<string> untranslated = new List<string>();
                List<string> locales = Directory.GetDirectories(root).Select((string d) => Path.GetFileName(d)!).ToList();
                MuxAssert.AreEqual(12, locales.Count, "twelve locales");
                foreach (string locale in locales)
                {
                    Dictionary<string, string> strings = Strings(Path.Combine(root, locale));
                    foreach (string key in _TuiShellKeys.Concat(_DesktopKeys).Concat(_VsCodeKeys).Append("tui.commands.steer"))
                    {
                        if (!strings.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value)) missing.Add(locale + ":" + key);
                        else if (locale != "en" && key != "tui.events.steered" && key != "main.steered" && value == english[key]) untranslated.Add(locale + ":" + key);
                    }
                }

                MuxAssert.AreEqual(string.Empty, string.Join(", ", missing), "missing strings");
                MuxAssert.AreEqual(string.Empty, string.Join(", ", untranslated), "untranslated strings");
            });
            addSync("EveryInteractiveBuilderPassesInbox", "The terminal, server, and desktop run builders pass a steering inbox (parity guard)", () =>
            {
                MuxAssert.Contains("Steering = job.Steering", RepositoryRoot.ReadText("src/Mux.Core/Jobs/AgentLoopJobRunner.cs"), "terminal jobs");
                string server = RepositoryRoot.ReadText("src/Mux.Server/Routes/ChatStreamHandler.cs");
                MuxAssert.Contains("Steering = steering", server, "server chat runs");
                MuxAssert.Contains("runHandle.Steering = steering", server, "server run handle");
                MuxAssert.Contains("steering.Close()", server, "server closes the inbox");
                MuxAssert.Contains("Steering = Steering", RepositoryRoot.ReadText("src/Mux.Desktop.Core/Conversation/AgentLoopTurnRunner.cs"), "desktop runs");
                MuxAssert.DoesNotContain("Steering", RepositoryRoot.ReadText("src/Mux.Core/Subagents/AgentLoopSubagentExecutor.cs"), "subagents are never steered");
            });
            addSync("DocsDescribeSteering", "The REST and WebSocket references describe the route, the action, the events, and the error codes", () =>
            {
                string rest = RepositoryRoot.ReadText("docs/REST_API.md");
                MuxAssert.Contains("### `POST /v3.0/api/runs/{runId}/steer`", rest, "route heading");
                foreach (string code in new string[] { "RunFinished", "RunNotSteerable", "SteeringFull", "steering_undelivered", "run_steered" }) MuxAssert.Contains(code, rest, "REST mentions " + code);
                string ws = RepositoryRoot.ReadText("WEBSOCKETS_API.md");
                MuxAssert.Contains("### `steer`", ws, "ws action");
                MuxAssert.Contains("| `run_steered` |", ws, "ws event row");
            });
        }

        #endregion

        #region Private-Methods

        private static Dictionary<string, string> Strings(string directory)
        {
            Dictionary<string, string> strings = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string file in new string[] { "tui-shell.json", "tui-skills.json", "desktop.json", "vscode-runtime.json" })
            {
                string path = Path.Combine(directory, file);
                if (!File.Exists(path)) continue;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
                {
                    foreach (JsonProperty property in doc.RootElement.EnumerateObject())
                    {
                        if (property.Value.ValueKind == JsonValueKind.String) strings[property.Name] = property.Value.GetString() ?? string.Empty;
                    }
                }
            }

            return strings;
        }

        #endregion
    }
}
