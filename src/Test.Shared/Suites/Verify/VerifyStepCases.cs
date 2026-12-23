namespace Test.Shared.Suites.Verify
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Core.Verify;

    /// <summary>
    /// Verify cases for <see cref="VerifyStep"/> decisions, driven by a scripted runner.
    /// </summary>
    public static class VerifyStepCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            addSync("StepShouldRunRules", "Verify runs only when a command is set and files changed", () =>
            {
                VerifyStep off = new VerifyStep(new VerifySettings(), "/w", new FakeShellCommandRunner());
                MuxAssert.IsFalse(off.ShouldRun(true), "no command");
                VerifyStep on = new VerifyStep(Settings("make test", 2), "/w", new FakeShellCommandRunner());
                MuxAssert.IsFalse(on.ShouldRun(false), "no changes");
                MuxAssert.IsTrue(on.ShouldRun(true), "command and changes");
            });
            addSync("StepGuardsArguments", "The constructor rejects null settings and a blank directory", () =>
            {
                MuxAssert.Throws<ArgumentNullException>(() => new VerifyStep(null!, "/w"), "null settings");
                MuxAssert.Throws<ArgumentException>(() => new VerifyStep(new VerifySettings(), "  "), "blank directory");
            });
            add("StepRunWithoutCommandThrows", "RunAsync with verify off throws InvalidOperationException", async (CancellationToken ct) =>
            {
                VerifyStep off = new VerifyStep(new VerifySettings(), "/w", new FakeShellCommandRunner());
                await MuxAssert.ThrowsAsync<InvalidOperationException>(() => off.RunAsync(ct), "off").ConfigureAwait(false);
            });
            add("StepPassReportsPassed", "A passing command gives the passed outcome and no hand-back", async (CancellationToken ct) =>
            {
                FakeShellCommandRunner runner = new FakeShellCommandRunner().ThenPass();
                VerifySettings settings = Settings("npm test", 2);
                settings.TimeoutMs = 4321;
                settings.OutputBytes = 2222;
                VerifyStep step = new VerifyStep(settings, "/work", runner);
                VerifyStartedEvent started = step.CreateStartedEvent();
                MuxAssert.AreEqual("npm test", started.Command, "started command");
                MuxAssert.AreEqual(1, started.Attempt, "started attempt");
                VerifyOutcome outcome = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.IsFalse(outcome.HandBack, "no hand-back");
                MuxAssert.IsNull(outcome.FeedbackMessage, "no feedback");
                MuxAssert.AreEqual(VerifyCompletedEvent.OutcomePassed, outcome.Event.Outcome, "passed");
                MuxAssert.IsTrue(outcome.Event.Passed, "passed flag");
                MuxAssert.AreEqual(1, outcome.Event.Attempt, "attempt 1");
                MuxAssert.AreEqual("npm test", runner.Commands[0], "command run");
                MuxAssert.AreEqual("/work", runner.WorkingDirectories[0], "directory");
                MuxAssert.AreEqual(4321, runner.Timeouts[0], "timeout passed through");
                MuxAssert.AreEqual(2222, runner.OutputLimits[0], "output limit passed through");
                MuxAssert.IsFalse(step.Exhausted, "not exhausted");
                MuxAssert.IsTrue(step.ShouldRun(true), "can run again after more changes");
            });
            add("StepFailHandsBackWithDetails", "A failure hands back the command, exit code, attempt count, and output", async (CancellationToken ct) =>
            {
                FakeShellCommandRunner runner = new FakeShellCommandRunner().ThenFail(7, "Assert.Equal failed\nexpected 3 got 4");
                VerifyStep step = new VerifyStep(Settings("dotnet test", 2), "/w", runner);
                VerifyOutcome outcome = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.IsTrue(outcome.HandBack, "handed back");
                MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeHandedBack, outcome.Event.Outcome, "outcome");
                MuxAssert.AreEqual(7, outcome.Event.ExitCode, "exit code on event");
                string message = outcome.FeedbackMessage!;
                MuxAssert.Contains("`dotnet test`", message, "command named");
                MuxAssert.Contains("exit code 7", message, "exit code named");
                MuxAssert.Contains("attempt 1 of 2", message, "attempt count");
                MuxAssert.Contains("expected 3 got 4", message, "output included");
                MuxAssert.Contains("```", message, "output fenced");
                MuxAssert.AreEqual(1, step.HandBacks, "one hand-back");
            });
            add("StepLimitStopsVerify", "After maxAttempts hand-backs the next failure reports limit_reached and verify stops", async (CancellationToken ct) =>
            {
                FakeShellCommandRunner runner = new FakeShellCommandRunner().ThenFail(1, "a").ThenFail(1, "b").ThenFail(1, "c");
                VerifyStep step = new VerifyStep(Settings("t", 2), "/w", runner);
                VerifyOutcome first = await step.RunAsync(ct).ConfigureAwait(false);
                VerifyOutcome second = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.Contains("attempt 2 of 2", second.FeedbackMessage!, "second attempt numbered");
                VerifyOutcome third = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeHandedBack, first.Event.Outcome, "first");
                MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeHandedBack, second.Event.Outcome, "second");
                MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeLimitReached, third.Event.Outcome, "third");
                MuxAssert.IsFalse(third.HandBack, "no third hand-back");
                MuxAssert.IsTrue(step.Exhausted, "exhausted");
                MuxAssert.IsFalse(step.ShouldRun(true), "does not run again");
                MuxAssert.AreEqual(3, step.Attempts, "three attempts");
                MuxAssert.AreEqual(3, third.Event.Attempt, "attempt numbered 3");
            });
            add("StepZeroAttemptsOnlyReports", "With maxAttempts 0 a failure is reported, never handed back", async (CancellationToken ct) =>
            {
                VerifyStep step = new VerifyStep(Settings("t", 0), "/w", new FakeShellCommandRunner().ThenFail(2, "boom"));
                VerifyOutcome outcome = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual(VerifyCompletedEvent.OutcomeReported, outcome.Event.Outcome, "reported");
                MuxAssert.IsFalse(outcome.HandBack, "no hand-back");
                MuxAssert.IsTrue(step.Exhausted, "stops for the run");
                MuxAssert.AreEqual("boom", outcome.Event.Output, "output on event");
            });
            add("StepTimeoutAndStartFailureWording", "Timeouts and start failures are explained in the hand-back", async (CancellationToken ct) =>
            {
                VerifySettings settings = Settings("slow", 3);
                settings.TimeoutMs = 2500;
                FakeShellCommandRunner runner = new FakeShellCommandRunner()
                    .Then(new ShellCommandResult(-1, true, false, "partial", false, 2500))
                    .Then(new ShellCommandResult(-1, false, true, "no shell", false, 0));
                VerifyStep step = new VerifyStep(settings, "/w", runner);
                VerifyOutcome timedOut = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.Contains("killed after 2500 ms", timedOut.FeedbackMessage!, "timeout explained");
                MuxAssert.IsTrue(timedOut.Event.TimedOut, "event timed out");
                VerifyOutcome noStart = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.Contains("could not start", noStart.FeedbackMessage!, "start failure explained");
            });
            add("StepTruncatedOutputSaysLastPart", "Trimmed output is labelled as the last part", async (CancellationToken ct) =>
            {
                FakeShellCommandRunner runner = new FakeShellCommandRunner().Then(new ShellCommandResult(1, false, false, "[earlier output trimmed]\ntail", true, 1));
                VerifyStep step = new VerifyStep(Settings("t", 1), "/w", runner);
                VerifyOutcome outcome = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.Contains("Output (last part):", outcome.FeedbackMessage!, "label");
            });
            add("StepCopiesSettings", "Changing the settings object after construction does not change the step", async (CancellationToken ct) =>
            {
                VerifySettings settings = Settings("first", 2);
                FakeShellCommandRunner runner = new FakeShellCommandRunner().ThenPass();
                VerifyStep step = new VerifyStep(settings, "/w", runner);
                settings.Command = "second";
                await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual("first", runner.Commands[0], "copied command");
                MuxAssert.AreEqual("first", step.Settings.Command, "exposed copy");
            });
            add("StepPassResetsNothingButCountsAttempts", "A pass after a hand-back keeps counting attempts", async (CancellationToken ct) =>
            {
                VerifyStep step = new VerifyStep(Settings("t", 2), "/w", new FakeShellCommandRunner().ThenFail(1, "x").ThenPass());
                await step.RunAsync(ct).ConfigureAwait(false);
                VerifyOutcome pass = await step.RunAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual(2, pass.Event.Attempt, "attempt 2");
                MuxAssert.AreEqual(VerifyCompletedEvent.OutcomePassed, pass.Event.Outcome, "passed");
                MuxAssert.AreEqual(1, step.HandBacks, "one hand-back");
            });
        }

        #endregion

        #region Private-Methods

        private static VerifySettings Settings(string command, int maxAttempts)
        {
            return new VerifySettings { Command = command, MaxAttempts = maxAttempts };
        }

        #endregion
    }
}
