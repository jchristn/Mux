namespace Test.Shared.Suites.Verify
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Verify;

    /// <summary>
    /// Verify cases for <see cref="ShellCommandRunner"/> against real shell processes.
    /// </summary>
    public static class ShellCommandRunnerCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            ShellCommandRunner runner = new ShellCommandRunner();

            add("RunnerSuccessCapturesOutput", "A passing command reports exit 0 and its stdout", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                ShellCommandResult result = await runner.RunAsync("echo HELLO_VERIFY", dir, 30000, 4096, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.Succeeded, "succeeded");
                MuxAssert.AreEqual(0, result.ExitCode, "exit 0");
                MuxAssert.Contains("HELLO_VERIFY", result.Output, "stdout captured");
                MuxAssert.IsFalse(result.TimedOut, "not timed out");
                MuxAssert.IsFalse(result.StartFailed, "started");
                MuxAssert.IsFalse(result.OutputTruncated, "not truncated");
                MuxAssert.IsTrue(result.DurationMs >= 0, "duration recorded");
            }));
            add("RunnerNonZeroExit", "A failing command reports its exit code", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                ShellCommandResult result = await runner.RunAsync("exit 3", dir, 30000, 4096, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(result.Succeeded, "failed");
                MuxAssert.AreEqual(3, result.ExitCode, "exit 3");
            }));
            add("RunnerCapturesStderr", "Stdout and stderr are both captured", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                ShellCommandResult result = await runner.RunAsync("echo OUT_PART && " + VerifyTestSupport.StdErrCommand("ERR_PART"), dir, 30000, 4096, ct).ConfigureAwait(false);
                MuxAssert.Contains("OUT_PART", result.Output, "stdout");
                MuxAssert.Contains("ERR_PART", result.Output, "stderr");
            }));
            add("RunnerRunsInWorkingDirectory", "The command runs in the given working directory", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                File.WriteAllText(Path.Combine(dir, "marker-file.txt"), "MARKER_CONTENT");
                ShellCommandResult result = await runner.RunAsync(VerifyTestSupport.FileContainsCommand("marker-file.txt", "MARKER_CONTENT"), dir, 30000, 4096, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.Succeeded, "found the file relative to the directory: " + result.Output);
                ShellCommandResult pwd = await runner.RunAsync(VerifyTestSupport.PrintWorkingDirectoryCommand(), dir, 30000, 4096, ct).ConfigureAwait(false);
                MuxAssert.Contains(Path.GetFileName(dir), pwd.Output, "pwd is the directory");
            }));
            add("RunnerShellSyntaxWorks", "Quotes, pipes, and && go through the shell unchanged", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string command = VerifyTestSupport.IsWindows ? "echo \"quoted words\" && echo SECOND" : "echo \"quoted words\" | tr a-z A-Z && echo SECOND";
                ShellCommandResult result = await runner.RunAsync(command, dir, 30000, 4096, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.Succeeded, "succeeded");
                MuxAssert.Contains(VerifyTestSupport.IsWindows ? "quoted words" : "QUOTED WORDS", result.Output, "first part");
                MuxAssert.Contains("SECOND", result.Output, "second part");
            }));
            add("RunnerTimeoutKills", "A command past its timeout is killed and reported", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                ShellCommandResult result = await runner.RunAsync(VerifyTestSupport.SleepCommand(20), dir, 1000, 4096, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.TimedOut, "timed out");
                MuxAssert.AreEqual(-1, result.ExitCode, "exit -1");
                MuxAssert.IsFalse(result.Succeeded, "not succeeded");
                MuxAssert.Contains("[killed after 1000 ms]", result.Output, "marker");
                MuxAssert.IsTrue(result.DurationMs < 15000, "killed promptly, took " + result.DurationMs);
            }));
            add("RunnerCancellationThrows", "Caller cancellation kills the process and throws", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(500);
                    DateTime started = DateTime.UtcNow;
                    await MuxAssert.ThrowsAsync<OperationCanceledException>(() => runner.RunAsync(VerifyTestSupport.SleepCommand(20), dir, 60000, 4096, cts.Token), "cancelled").ConfigureAwait(false);
                    MuxAssert.IsTrue((DateTime.UtcNow - started).TotalSeconds < 15, "stopped promptly");
                }

                using (CancellationTokenSource already = new CancellationTokenSource())
                {
                    already.Cancel();
                    await MuxAssert.ThrowsAsync<OperationCanceledException>(() => runner.RunAsync("echo x", dir, 60000, 4096, already.Token), "pre-cancelled").ConfigureAwait(false);
                }
            }));
            add("RunnerKeepsTailOfOutput", "Long output keeps only the last part, with a marker", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                ShellCommandResult result = await runner.RunAsync(VerifyTestSupport.ManyLinesCommand(400), dir, 60000, 200, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.OutputTruncated, "truncated");
                MuxAssert.Contains("[earlier output trimmed]", result.Output, "marker");
                MuxAssert.Contains("line-400", result.Output, "last line kept");
                MuxAssert.DoesNotContain("line-1\n", result.Output, "first line dropped");
                MuxAssert.IsTrue(result.Output.Length <= 200 + "[earlier output trimmed]\n".Length, "within limit");
            }));
            add("RunnerMissingDirectoryIsStartFailure", "A missing working directory is a start failure, not an exception", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                ShellCommandResult result = await runner.RunAsync("echo x", Path.Combine(dir, "nope"), 30000, 4096, ct).ConfigureAwait(false);
                MuxAssert.IsTrue(result.StartFailed, "start failed");
                MuxAssert.AreEqual(-1, result.ExitCode, "exit -1");
                MuxAssert.Contains("does not exist", result.Output, "explains");
            }));
            add("RunnerRejectsBadArguments", "Blank command or directory and non-positive limits throw", async (CancellationToken ct) =>
            {
                await MuxAssert.ThrowsAsync<ArgumentException>(() => runner.RunAsync(" ", ".", 1000, 10, ct), "blank command").ConfigureAwait(false);
                await MuxAssert.ThrowsAsync<ArgumentException>(() => runner.RunAsync("echo", " ", 1000, 10, ct), "blank dir").ConfigureAwait(false);
                await MuxAssert.ThrowsAsync<ArgumentOutOfRangeException>(() => runner.RunAsync("echo", ".", 0, 10, ct), "zero timeout").ConfigureAwait(false);
                await MuxAssert.ThrowsAsync<ArgumentOutOfRangeException>(() => runner.RunAsync("echo", ".", 1000, 0, ct), "zero output").ConfigureAwait(false);
            });
            add("RunnerStdinIsClosed", "A command that reads stdin sees end of input instead of hanging", (CancellationToken ct) => VerifyTestSupport.WithTempAsync(async (string dir) =>
            {
                string command = VerifyTestSupport.IsWindows ? "more" : "cat";
                ShellCommandResult result = await runner.RunAsync(command, dir, 10000, 4096, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(result.TimedOut, "did not hang waiting for input");
            }));
        }

        #endregion
    }
}
