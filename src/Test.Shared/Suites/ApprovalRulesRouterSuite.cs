namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Approvals;
    using Mux.Core.Approvals.Rules;
    using Mux.Core.Enums;
    using Mux.Core.Tools;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for approval rules inside <see cref="ApprovalRouter"/> and <see cref="AgentLoop"/>: how rules
    /// combine with each approval policy, the answers that save rules, the response parser, and the events a run
    /// emits for matched and saved rules.
    /// </summary>
    public static class ApprovalRulesRouterSuite
    {
        private const string SuiteId = "ApprovalRulesRouter";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Approval rules in the router and the agent loop", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "AllowRuleSkipsPrompt", "Ask policy: an allow rule approves without a prompt; other calls still prompt", async (CancellationToken ct) =>
                {
                    Counter prompts = new Counter();
                    ApprovalRouter router = Router(ApprovalPolicyEnum.Ask, new ApprovalRule("run_process", "dotnet test *", ApprovalRuleActionEnum.Allow));
                    ApprovalRequest allowed = Request("run_process", "dotnet test a.csproj");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(allowed, Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "allowed");
                    MuxAssert.AreEqual(0, prompts.Value, "no prompt");
                    MuxAssert.Contains("#1", allowed.MatchedRule, "matched rule recorded");
                    MuxAssert.AreEqual("dotnet test a.csproj", allowed.Subject, "subject recorded");
                    MuxAssert.IsFalse(await router.RequestApprovalAsync(Request("run_process", "dotnet test a; rm -rf /"), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "chained command falls back to the prompt");
                    MuxAssert.AreEqual(1, prompts.Value, "prompted for the chained command");
                }),

                new TestCaseDescriptor(SuiteId, "DenyRuleRefusesWithMessage", "Ask policy: a deny rule refuses without a prompt and names the rule", async (CancellationToken ct) =>
                {
                    Counter prompts = new Counter();
                    ApprovalRouter router = Router(ApprovalPolicyEnum.Ask, new ApprovalRule("run_process", "git push*", ApprovalRuleActionEnum.Deny) { Description = "push from the terminal" });
                    ApprovalRequest request = Request("run_process", "git push origin main");
                    MuxAssert.IsFalse(await router.RequestApprovalAsync(request, Escalate(ApprovalDecision.Approved, prompts), ct).ConfigureAwait(false), "denied");
                    MuxAssert.AreEqual(0, prompts.Value, "no prompt");
                    MuxAssert.Contains("denied by approval rule #1", request.RuleDenyMessage, "message names the rule");
                    MuxAssert.Contains("push from the terminal", request.RuleDenyMessage, "message carries the description");
                }),

                new TestCaseDescriptor(SuiteId, "AskRuleOverridesAutoSafeAndSessionGrant", "An ask rule prompts even for read-only tools under AutoSafe and after an always answer", async (CancellationToken ct) =>
                {
                    Counter prompts = new Counter();
                    ApprovalRouter router = Router(ApprovalPolicyEnum.AutoSafe, new ApprovalRule("read_file", ".env*", ApprovalRuleActionEnum.Ask));
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(Request("read_file", "src/a.cs", ToolMutationKind.ReadOnly), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "ordinary read auto-approved");
                    MuxAssert.AreEqual(0, prompts.Value, "no prompt for an ordinary read");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(Request("read_file", ".env", ToolMutationKind.ReadOnly), Escalate(ApprovalDecision.AlwaysThisSession, prompts), ct).ConfigureAwait(false), "approved by the prompt");
                    MuxAssert.AreEqual(1, prompts.Value, "the ask rule prompted");
                    MuxAssert.IsFalse(await router.RequestApprovalAsync(Request("read_file", ".env.local", ToolMutationKind.ReadOnly), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "a session grant does not silence an ask rule");
                    MuxAssert.AreEqual(2, prompts.Value, "prompted again");
                }),

                new TestCaseDescriptor(SuiteId, "AutoApproveHonorsOnlyHardDeny", "AutoApprove: a soft deny does not apply, a hard deny does", async (CancellationToken ct) =>
                {
                    Counter prompts = new Counter();
                    ApprovalRouter router = Router(ApprovalPolicyEnum.AutoApprove,
                        new ApprovalRule("run_process", "git push*", ApprovalRuleActionEnum.Deny),
                        new ApprovalRule("run_process", "rm -rf *", ApprovalRuleActionEnum.Deny, true));
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(Request("run_process", "git push"), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "soft deny ignored under AutoApprove");
                    ApprovalRequest hard = Request("run_process", "ls && rm -rf /");
                    MuxAssert.IsFalse(await router.RequestApprovalAsync(hard, Escalate(ApprovalDecision.Approved, prompts), ct).ConfigureAwait(false), "hard deny refuses");
                    MuxAssert.Contains("#2", hard.RuleDenyMessage, "names the hard rule");
                    MuxAssert.AreEqual(0, prompts.Value, "never prompts");
                }),

                new TestCaseDescriptor(SuiteId, "DenyPolicyAllowList", "Deny policy: allow rules form a safe list for headless runs; everything else is refused", async (CancellationToken ct) =>
                {
                    Counter prompts = new Counter();
                    ApprovalRouter router = Router(ApprovalPolicyEnum.Deny, new ApprovalRule("run_process", "dotnet build*", ApprovalRuleActionEnum.Allow));
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(Request("run_process", "dotnet build"), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "allowed under Deny");
                    ApprovalRequest other = Request("run_process", "curl evil");
                    MuxAssert.IsFalse(await router.RequestApprovalAsync(other, Escalate(ApprovalDecision.Approved, prompts), ct).ConfigureAwait(false), "others refused");
                    MuxAssert.IsNull(other.RuleDenyMessage, "the policy, not a rule, refused it");
                    MuxAssert.AreEqual(0, prompts.Value, "Deny never prompts");
                }),

                new TestCaseDescriptor(SuiteId, "SavedToolAnswerPersists", "Answering always-tool saves an allow rule for the tool and applies it at once", async (CancellationToken ct) =>
                {
                    RecordingPersister persister = new RecordingPersister();
                    ApprovalRouter router = new ApprovalRouter(ApprovalPolicyEnum.Ask, null, new ApprovalRuleSet(), Path.GetTempPath(), persister);
                    Counter prompts = new Counter();
                    ApprovalRequest first = Request("write_file", "a.txt");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(first, Escalate(ApprovalDecision.AlwaysToolSaved, prompts), ct).ConfigureAwait(false), "approved");
                    MuxAssert.AreEqual(1, persister.Saved.Count, "persisted");
                    MuxAssert.AreEqual("write_file", persister.Saved[0].Tool, "tool rule");
                    MuxAssert.IsNull(persister.Saved[0].Pattern, "no pattern");
                    MuxAssert.Contains("allow write_file", first.SavedRule, "saved rule reported");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(Request("write_file", "b.txt"), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "applies at once");
                    MuxAssert.AreEqual(1, prompts.Value, "prompted only the first time");
                    MuxAssert.AreEqual(1, router.Rules.Count, "rule is in the live set");
                }),

                new TestCaseDescriptor(SuiteId, "SavedPatternAnswerPersists", "Answering always-pattern saves the chosen or suggested pattern", async (CancellationToken ct) =>
                {
                    RecordingPersister persister = new RecordingPersister();
                    ApprovalRouter router = new ApprovalRouter(ApprovalPolicyEnum.Ask, null, new ApprovalRuleSet(), Path.GetTempPath(), persister);
                    Counter prompts = new Counter();
                    ApprovalRequest suggested = Request("run_process", "npm run build");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(suggested, Escalate(ApprovalDecision.AlwaysPatternSaved, prompts), ct).ConfigureAwait(false), "approved");
                    MuxAssert.AreEqual("npm run *", suggested.SuggestedPattern, "suggested");
                    MuxAssert.AreEqual("npm run *", persister.Saved[0].Pattern, "the suggested pattern is saved");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(Request("run_process", "npm run lint"), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "matches the saved pattern");
                    MuxAssert.IsFalse(await router.RequestApprovalAsync(Request("run_process", "npm publish"), Escalate(ApprovalDecision.Denied, prompts), ct).ConfigureAwait(false), "does not widen to the tool");

                    ApprovalRequest chosen = Request("run_process", "make all");
                    Func<ApprovalRequest, CancellationToken, Task<ApprovalDecision>> answer = (ApprovalRequest r, CancellationToken token) => Task.FromResult(ApprovalResponseParser.Apply("always-pattern:make *", r));
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(chosen, answer, ct).ConfigureAwait(false), "approved");
                    MuxAssert.AreEqual("make *", persister.Saved[1].Pattern, "the chosen pattern wins over the suggestion");
                }),

                new TestCaseDescriptor(SuiteId, "SavedPatternWithoutPatternApprovesOnce", "always-pattern with no pattern to save approves once and never saves an allow-all rule", async (CancellationToken ct) =>
                {
                    RecordingPersister persister = new RecordingPersister();
                    ApprovalRouter router = new ApprovalRouter(ApprovalPolicyEnum.Ask, null, new ApprovalRuleSet(), Path.GetTempPath(), persister);
                    ApprovalRequest request = Request("github.create_issue", "{\"a\":1}");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(request, Escalate(ApprovalDecision.AlwaysPatternSaved, new Counter()), ct).ConfigureAwait(false), "approved once");
                    MuxAssert.AreEqual(0, persister.Saved.Count, "nothing saved");
                    MuxAssert.AreEqual(0, router.Rules.Count, "no live rule");
                    MuxAssert.IsNotNull(request.SaveError, "the reason is reported");
                }),

                new TestCaseDescriptor(SuiteId, "PersistFailureStillApproves", "A failing save approves the call and reports the error; a bad pattern is not saved", async (CancellationToken ct) =>
                {
                    RecordingPersister failing = new RecordingPersister { Fail = true };
                    ApprovalRouter router = new ApprovalRouter(ApprovalPolicyEnum.Ask, null, new ApprovalRuleSet(), Path.GetTempPath(), failing);
                    ApprovalRequest request = Request("write_file", "a.txt");
                    MuxAssert.IsTrue(await router.RequestApprovalAsync(request, Escalate(ApprovalDecision.AlwaysToolSaved, new Counter()), ct).ConfigureAwait(false), "approved");
                    MuxAssert.Contains("Could not save", request.SaveError, "error reported");

                    ApprovalRequest bad = Request("run_process", "ls");
                    Func<ApprovalRequest, CancellationToken, Task<ApprovalDecision>> answer = (ApprovalRequest r, CancellationToken token) => Task.FromResult(ApprovalResponseParser.Apply("always-pattern:a\u0001b", r));
                    RecordingPersister ok = new RecordingPersister();
                    ApprovalRouter second = new ApprovalRouter(ApprovalPolicyEnum.Ask, null, new ApprovalRuleSet(), Path.GetTempPath(), ok);
                    MuxAssert.IsTrue(await second.RequestApprovalAsync(bad, answer, ct).ConfigureAwait(false), "approved once");
                    MuxAssert.AreEqual(0, ok.Saved.Count, "invalid pattern not saved");
                    MuxAssert.Contains("control", bad.SaveError, "reason given");
                }),

                new TestCaseDescriptor(SuiteId, "ResponseParser", "Response parser: every answer maps to its decision", (CancellationToken ct) =>
                {
                    MuxAssert.AreEqual(ApprovalDecision.Approved, ApprovalResponseParser.Parse("y"), "y");
                    MuxAssert.AreEqual(ApprovalDecision.Approved, ApprovalResponseParser.Parse("YES"), "yes");
                    MuxAssert.AreEqual(ApprovalDecision.Denied, ApprovalResponseParser.Parse(" n "), "n");
                    MuxAssert.AreEqual(ApprovalDecision.Denied, ApprovalResponseParser.Parse("No"), "no");
                    MuxAssert.AreEqual(ApprovalDecision.AlwaysThisSession, ApprovalResponseParser.Parse("always"), "always");
                    MuxAssert.AreEqual(ApprovalDecision.AlwaysToolSaved, ApprovalResponseParser.Parse("always-tool"), "always-tool");
                    MuxAssert.AreEqual(ApprovalDecision.AlwaysPatternSaved, ApprovalResponseParser.Parse("always-pattern"), "always-pattern");
                    ApprovalRequest request = new ApprovalRequest();
                    MuxAssert.AreEqual(ApprovalDecision.AlwaysPatternSaved, ApprovalResponseParser.Apply("Always-Pattern: Git Log *", request), "with a pattern");
                    MuxAssert.AreEqual("Git Log *", request.ChosenPattern, "pattern case kept");
                    MuxAssert.AreEqual("always-pattern:x *", ApprovalResponseParser.ForPattern(" x * "), "ForPattern");
                    MuxAssert.AreEqual("always-pattern", ApprovalResponseParser.ForPattern(null), "ForPattern without a pattern");
                    MuxAssert.IsTrue(ApprovalResponseParser.IsRecognized("always-pattern:x"), "recognized");
                    MuxAssert.IsFalse(ApprovalResponseParser.IsRecognized("sure"), "not recognized");
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "RemoteVerdicts", "Remote verdicts: only canonical answers approve; anything else denies", (CancellationToken ct) =>
                {
                    MuxAssert.AreEqual("y", ApprovalResponseParser.NormalizeRemote("Y"), "y");
                    MuxAssert.AreEqual("always", ApprovalResponseParser.NormalizeRemote("always"), "always");
                    MuxAssert.AreEqual("always-tool", ApprovalResponseParser.NormalizeRemote(" ALWAYS-TOOL "), "always-tool");
                    MuxAssert.AreEqual("always-pattern", ApprovalResponseParser.NormalizeRemote("always-pattern"), "always-pattern");
                    MuxAssert.AreEqual("always-pattern:Dotnet *", ApprovalResponseParser.NormalizeRemote("always-pattern: Dotnet *"), "pattern case kept");
                    MuxAssert.AreEqual("always-pattern", ApprovalResponseParser.NormalizeRemote("always-pattern:  "), "empty pattern");
                    foreach (string other in new[] { "yes", "ok", "", "approve", "alwaysx" })
                    {
                        MuxAssert.AreEqual("n", ApprovalResponseParser.NormalizeRemote(other), "'" + other + "' denies");
                    }

                    MuxAssert.AreEqual("n", ApprovalResponseParser.NormalizeRemote(null), "null denies");
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "AgentLoopRuleEvents", "Through AgentLoop: a deny rule surfaces its message, and an always-pattern answer emits the saved rule", async (CancellationToken ct) =>
                {
                    string tempDir = Path.Combine(Path.GetTempPath(), "mux_rules_loop_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tempDir);
                    try
                    {
                        List<AgentEvent> denied = await RunOneToolAsync(tempDir, new ApprovalRuleSet(new[] { new ApprovalRule("read_file", "secret*", ApprovalRuleActionEnum.Deny) }), null, "y", ct).ConfigureAwait(false);
                        ErrorEvent? error = denied.OfType<ErrorEvent>().FirstOrDefault(e => e.Code == "tool_call_denied");
                        MuxAssert.IsNotNull(error, "denied");
                        MuxAssert.Contains("denied by approval rule #1", error!.Message, "rule named in the denial");

                        RecordingPersister persister = new RecordingPersister();
                        List<AgentEvent> saved = await RunOneToolAsync(tempDir, new ApprovalRuleSet(), persister, "always-pattern", ct).ConfigureAwait(false);
                        ToolCallApprovedEvent? approved = saved.OfType<ToolCallApprovedEvent>().FirstOrDefault();
                        MuxAssert.IsNotNull(approved, "approved event");
                        MuxAssert.Contains("allow read_file \"secret.txt\"", approved!.SavedRule, "saved rule on the event");
                        MuxAssert.AreEqual(1, persister.Saved.Count, "persisted");
                        string json = AgentEventSerializer.ToEnvelopeLine(approved, true);
                        using JsonDocument doc = JsonDocument.Parse(json);
                        MuxAssert.IsTrue(doc.RootElement.TryGetProperty("savedRule", out JsonElement _), "serialized: " + json);

                        List<AgentEvent> matched = await RunOneToolAsync(tempDir, new ApprovalRuleSet(new[] { new ApprovalRule("read_file", null, ApprovalRuleActionEnum.Allow) }), null, "n", ct).ConfigureAwait(false);
                        ToolCallApprovedEvent? byRule = matched.OfType<ToolCallApprovedEvent>().FirstOrDefault();
                        MuxAssert.IsNotNull(byRule, "approved by the rule although the prompt would deny");
                        MuxAssert.Contains("#1", byRule!.MatchedRule, "matched rule on the event");
                    }
                    finally
                    {
                        if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                    }
                })
            });
        }

        private static async Task<List<AgentEvent>> RunOneToolAsync(string workingDirectory, ApprovalRuleSet rules, IApprovalRulePersister? persister, string answer, CancellationToken ct)
        {
            using MockHttpServer server = new MockHttpServer();
            string toolCall = "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"call_r\",\"function\":{\"name\":\"read_file\",\"arguments\":\"{\\\"file_path\\\":\\\"secret.txt\\\"}\"}}]},\"finish_reason\":\"tool_calls\"}]}";
            server.RegisterStreamingResponse("read it", new List<string> { toolCall });
            server.RegisterStreamingResponse("tool_call_id", new List<string> { "{\"choices\":[{\"delta\":{\"content\":\"done\"},\"finish_reason\":\"stop\"}]}" });
            server.Start();

            AgentLoopOptions options = new AgentLoopOptions(AgentTestHarness.BuildMockEndpoint(server.BaseUrl))
            {
                ApprovalPolicy = ApprovalPolicyEnum.Ask,
                MaxIterations = 3,
                WorkingDirectory = workingDirectory,
                ApprovalRules = rules,
                ApprovalRulePersister = persister,
                PromptUserFunc = (Mux.Core.Models.ToolCall tc) => Task.FromResult(answer)
            };

            return await AgentTestHarness.CollectEventsAsync(options, "read it", ct).ConfigureAwait(false);
        }

        private static ApprovalRouter Router(ApprovalPolicyEnum policy, params ApprovalRule[] rules)
        {
            return new ApprovalRouter(policy, null, new ApprovalRuleSet(rules), Path.GetTempPath(), null);
        }

        private static ApprovalRequest Request(string tool, string text, ToolMutationKind kind = ToolMutationKind.Mutating)
        {
            return new ApprovalRequest
            {
                JobId = "j1",
                ToolCallId = "call",
                ToolName = tool,
                ArgumentsSummary = ApprovalSubjectBuilder.ArgumentsFor(tool, text),
                MutationKind = kind
            };
        }

        private static Func<ApprovalRequest, CancellationToken, Task<ApprovalDecision>> Escalate(ApprovalDecision decision, Counter counter)
        {
            return (ApprovalRequest request, CancellationToken token) =>
            {
                counter.Value++;
                return Task.FromResult(decision);
            };
        }

        private sealed class Counter
        {
            public int Value { get; set; }
        }

        private sealed class RecordingPersister : IApprovalRulePersister
        {
            public List<ApprovalRule> Saved { get; } = new List<ApprovalRule>();

            public bool Fail { get; set; }

            public Task<bool> PersistAsync(ApprovalRule rule, CancellationToken token)
            {
                if (Fail) throw new IOException("disk full");
                Saved.Add(rule.Clone());
                return Task.FromResult(true);
            }
        }
    }
}
