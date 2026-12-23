namespace Test.Shared.Suites.Verify
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using Mux.Cli.Commands;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Server.Administration;
    using Test.Shared.Support;

    /// <summary>
    /// Verify cases for the surfaces: the JSONL and WebSocket envelope, the print flags, the settings catalog that
    /// drives the dashboard and REST settings, and a parity guard over every place that builds a run.
    /// </summary>
    public static class VerifySurfaceCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("EnvelopeVerifyStarted", "verify_started serializes its command and attempt", () =>
            {
                using (JsonDocument doc = JsonDocument.Parse(AgentEventSerializer.ToEnvelopeLine(new VerifyStartedEvent { Command = "dotnet test", Attempt = 2 })))
                {
                    MuxAssert.AreEqual("verify_started", doc.RootElement.GetProperty("eventType").GetString(), "event type");
                    MuxAssert.AreEqual("dotnet test", doc.RootElement.GetProperty("command").GetString(), "command");
                    MuxAssert.AreEqual(2, doc.RootElement.GetProperty("attempt").GetInt32(), "attempt");
                }
            });
            add("EnvelopeVerifyCompleted", "verify_completed serializes every field and redacts secrets in the output", () =>
            {
                VerifyCompletedEvent completed = new VerifyCompletedEvent
                {
                    Command = "make test",
                    Attempt = 1,
                    Passed = false,
                    ExitCode = 2,
                    TimedOut = false,
                    DurationMs = 1234,
                    Output = "token sk-abc123secret leaked",
                    Outcome = VerifyCompletedEvent.OutcomeHandedBack
                };
                using (JsonDocument doc = JsonDocument.Parse(AgentEventSerializer.ToEnvelopeLine(completed)))
                {
                    JsonElement root = doc.RootElement;
                    MuxAssert.AreEqual("verify_completed", root.GetProperty("eventType").GetString(), "event type");
                    MuxAssert.AreEqual("make test", root.GetProperty("command").GetString(), "command");
                    MuxAssert.AreEqual(1, root.GetProperty("attempt").GetInt32(), "attempt");
                    MuxAssert.IsFalse(root.GetProperty("passed").GetBoolean(), "passed");
                    MuxAssert.AreEqual(2, root.GetProperty("exitCode").GetInt32(), "exit code");
                    MuxAssert.IsFalse(root.GetProperty("timedOut").GetBoolean(), "timed out");
                    MuxAssert.AreEqual(1234L, root.GetProperty("durationMs").GetInt64(), "duration");
                    MuxAssert.AreEqual("handed_back", root.GetProperty("outcome").GetString(), "outcome");
                    MuxAssert.DoesNotContain("sk-abc123secret", root.GetProperty("output").GetString()!, "secret redacted");
                }
            });
            add("EventTypeWireNames", "The new event types have stable wire names in the enum", () =>
            {
                foreach (string name in new[] { "VerifyStarted", "VerifyCompleted" })
                {
                    System.Reflection.FieldInfo field = typeof(AgentEventTypeEnum).GetField(name)!;
                    System.Runtime.Serialization.EnumMemberAttribute member = (System.Runtime.Serialization.EnumMemberAttribute)Attribute.GetCustomAttribute(field, typeof(System.Runtime.Serialization.EnumMemberAttribute))!;
                    MuxAssert.AreEqual(name == "VerifyStarted" ? "verify_started" : "verify_completed", member.Value, name + " wire name");
                }

                MuxAssert.AreEqual(AgentEventTypeEnum.VerifyStarted, new VerifyStartedEvent().EventType, "started type");
                MuxAssert.AreEqual(AgentEventTypeEnum.VerifyCompleted, new VerifyCompletedEvent().EventType, "completed type");
            });
            add("PrintFlagsParse", "--verify sets a one-run command and --no-verify turns it off", () =>
            {
                MuxAssert.IsNull(CliArgumentParser.ParsePrint(new[] { "go" }).Verify, "unset by default");
                MuxAssert.IsFalse(CliArgumentParser.ParsePrint(new[] { "go" }).NoVerify, "no-verify off by default");
                MuxAssert.AreEqual("npm test", CliArgumentParser.ParsePrint(new[] { "--verify", "npm test", "go" }).Verify, "--verify value");
                MuxAssert.AreEqual("make check", CliArgumentParser.ParsePrint(new[] { "--verify=make check", "go" }).Verify, "--verify=value");
                MuxAssert.IsTrue(CliArgumentParser.ParsePrint(new[] { "--no-verify", "go" }).NoVerify, "--no-verify");
            });
            add("PrintResolveVerify", "Print resolves verify from settings and flags, and --no-verify wins", () =>
            {
                VerifySettings configured = new VerifySettings { Command = "dotnet test", MaxAttempts = 4, TimeoutMs = 9000 };
                PrintSettings none = new PrintSettings();
                VerifySettings? fromSettings = none.ResolveVerify(configured);
                MuxAssert.AreEqual("dotnet test", fromSettings!.Command, "settings command");
                MuxAssert.IsFalse(ReferenceEquals(configured, fromSettings), "a copy");
                PrintSettings flag = new PrintSettings { Verify = "npm test" };
                VerifySettings? overridden = flag.ResolveVerify(configured);
                MuxAssert.AreEqual("npm test", overridden!.Command, "flag command");
                MuxAssert.AreEqual(4, overridden.MaxAttempts, "attempts kept from settings");
                MuxAssert.AreEqual(9000, overridden.TimeoutMs, "timeout kept from settings");
                MuxAssert.AreEqual("dotnet test", configured.Command, "settings untouched");
                MuxAssert.IsNull(new PrintSettings { NoVerify = true, Verify = "x" }.ResolveVerify(configured), "--no-verify wins");
                MuxAssert.IsNull(none.ResolveVerify(new VerifySettings()), "no command anywhere is off");
                MuxAssert.IsNull(none.ResolveVerify(null), "null settings is off");
                MuxAssert.AreEqual("x", new PrintSettings { Verify = "x" }.ResolveVerify(null)!.Command, "flag alone works");
            });
            add("CatalogExposesVerify", "The settings catalog (REST and dashboard) lists every verify field with its range", () =>
            {
                Dictionary<string, SettingsField> fields = SettingsCatalog.All.Where((SettingsField f) => f.Path.StartsWith("verify.", StringComparison.Ordinal)).ToDictionary((SettingsField f) => f.Path);
                MuxAssert.AreEqual(4, fields.Count, "four verify fields");
                MuxAssert.IsTrue(fields.ContainsKey("verify.command"), "command");
                MuxAssert.AreEqual(0.0, fields["verify.maxAttempts"].Minimum, "attempts min");
                MuxAssert.AreEqual(10.0, fields["verify.maxAttempts"].Maximum, "attempts max");
                MuxAssert.AreEqual(1000.0, fields["verify.timeoutMs"].Minimum, "timeout min");
                MuxSettings settings = new MuxSettings();
                fields["verify.command"].Write(settings, "cargo test");
                fields["verify.maxAttempts"].Write(settings, 99L);
                MuxAssert.AreEqual("cargo test", settings.Verify.Command, "command set");
                MuxAssert.AreEqual(10, settings.Verify.MaxAttempts, "attempts clamped");
                fields["verify.command"].Write(settings, "  ");
                MuxAssert.IsFalse(settings.Verify.Enabled, "blank turns off");
                MuxAssert.AreEqual(string.Empty, fields["verify.command"].Read(settings), "reads back empty");
            });
            add("EverySurfacePassesVerify", "Every place that builds a run passes the verify setting (parity guard)", () =>
            {
                List<string> missing = new List<string>();
                int builders = 0;
                foreach (string file in Directory.EnumerateFiles(RepositoryRoot.Combine("src"), "*.cs", SearchOption.AllDirectories))
                {
                    string normalized = file.Replace('\\', '/');
                    if (normalized.Contains("/bin/", StringComparison.Ordinal) || normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/Test.", StringComparison.Ordinal)) continue;
                    if (normalized.EndsWith("/Subagents/AgentLoopSubagentExecutor.cs", StringComparison.Ordinal)) continue;
                    string text = File.ReadAllText(file);
                    foreach (Match match in Regex.Matches(text, @"new AgentLoopOptions\([^)]*\)\s*\{(?<body>.*?)\n\s*\};", RegexOptions.Singleline))
                    {
                        builders++;
                        if (!match.Groups["body"].Value.Contains("Verify =", StringComparison.Ordinal)) missing.Add(System.IO.Path.GetRelativePath(RepositoryRoot.Path, file));
                    }
                }

                MuxAssert.IsTrue(builders >= 6, "found the run builders (TUI, print, MCP, server, desktop, jobs): " + builders);
                MuxAssert.IsTrue(missing.Count == 0, "run builders without Verify: " + string.Join(", ", missing));
            });
            add("SubagentsNeverVerify", "Subagent runs do not inherit the verify setting", () =>
            {
                string text = RepositoryRoot.ReadText("src/Mux.Core/Subagents/AgentLoopSubagentExecutor.cs");
                MuxAssert.DoesNotContain("Verify =", text, "child options leave Verify unset");
            });
        }

        #endregion
    }
}
