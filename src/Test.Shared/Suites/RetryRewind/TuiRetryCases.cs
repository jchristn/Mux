namespace Test.Shared.Suites.RetryRewind
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Checkpoints;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Sessions;
    using TUIKit.Terminal;
    using static Test.Shared.Suites.RetryRewind.RetryTestSupport;

    /// <summary>
    /// <c>/retry</c>, <c>/undo --conversation</c>, and <c>/redo</c> in the terminal app, driven through a headless
    /// backend with a scripted runner that echoes the prompt (and, in git cases, writes it to <c>work.txt</c>).
    /// </summary>
    public static class TuiRetryCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("TuiRetryReruns", "/retry cuts the last turn and runs the same prompt again outside git", (CancellationToken ct) => WithTuiAsync(null, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "hello", 2).ConfigureAwait(false);
                await TurnAsync(app, backend, "world", 4).ConfigureAwait(false);
                Submit(backend, app, "/retry");
                await WaitUntilAsync(() => prompts.Count == 3 && Describe(app.BuildSnapshot().ConversationHistory) == "user:hello|assistant:Echo: hello|user:world|assistant:Echo: world", "rerun").ConfigureAwait(false);
                MuxAssert.AreEqual("world", prompts[2], "same prompt ran");
                MuxAssert.Contains("not a git repository", Join(app.TranscriptSnapshot()), "conversation-only notice");
            }));
            add("TuiRetryEdited", "/retry with text runs the new text in place of the last prompt and saves the store", (CancellationToken ct) => WithTuiAsync(null, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "hello", 2).ConfigureAwait(false);
                await TurnAsync(app, backend, "wrong question", 4).ConfigureAwait(false);
                Submit(backend, app, "/retry right question");
                await WaitUntilAsync(() => Describe(app.BuildSnapshot().ConversationHistory) == "user:hello|assistant:Echo: hello|user:right question|assistant:Echo: right question", "edited rerun").ConfigureAwait(false);
                await app.SaveSessionAsync().ConfigureAwait(false);
                SessionSnapshot saved = (await store.LoadAsync(manager.SessionId, ct).ConfigureAwait(false))!;
                MuxAssert.DoesNotContain("wrong question", Describe(saved.ConversationHistory), "store dropped the old turn");
                MuxAssert.Contains("right question", Describe(saved.ConversationHistory), "store has the new turn");
            }));
            add("TuiRetryNothing", "/retry on an empty conversation says there is nothing to retry and runs nothing", (CancellationToken ct) => WithTuiAsync(null, async (app, backend, manager, store, prompts, seen) =>
            {
                Submit(backend, app, "/retry");
                await WaitUntilAsync(() => Join(app.TranscriptSnapshot()).Contains("There is no turn to retry", StringComparison.Ordinal), "notice").ConfigureAwait(false);
                await Task.Delay(100).ConfigureAwait(false);
                MuxAssert.AreEqual(0, prompts.Count, "nothing ran");
            }));
            add("TuiUndoConversationNoGit", "/undo --conversation outside git removes the last turn from the conversation and the store", (CancellationToken ct) => WithTuiAsync(null, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "hello", 2).ConfigureAwait(false);
                await TurnAsync(app, backend, "world", 4).ConfigureAwait(false);
                await app.SaveSessionAsync().ConfigureAwait(false);
                Submit(backend, app, "/undo --conversation");
                await WaitUntilAsync(() => app.BuildSnapshot().ConversationHistory.Count == 2, "cut").ConfigureAwait(false);
                MuxAssert.Contains("Removed the last turn", Join(app.TranscriptSnapshot()), "notice");
                await WaitUntilAsync(() => store.LoadAsync(manager.SessionId, CancellationToken.None).GetAwaiter().GetResult()?.ConversationHistory.Count == 2, "store cut").ConfigureAwait(false);
            }));
            add("TuiUndoShortFlag", "/undo -c is the short form of --conversation", (CancellationToken ct) => WithTuiAsync(null, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "hello", 2).ConfigureAwait(false);
                Submit(backend, app, "/undo -c");
                await WaitUntilAsync(() => app.BuildSnapshot().ConversationHistory.Count == 0, "cut").ConfigureAwait(false);
            }));
            add("TuiUndoBadFlag", "/undo with an unknown argument prints the usage and changes nothing", (CancellationToken ct) => WithTuiAsync(null, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "hello", 2).ConfigureAwait(false);
                Submit(backend, app, "/undo --everything");
                await WaitUntilAsync(() => Join(app.TranscriptSnapshot()).Contains("Usage: /undo [--conversation]", StringComparison.Ordinal), "usage").ConfigureAwait(false);
                MuxAssert.AreEqual(2, app.BuildSnapshot().ConversationHistory.Count, "unchanged");
            }));
            add("TuiGitUndoRedoConversation", "In git, /undo --conversation restores files and conversation, and /redo brings both back", (CancellationToken ct) => InDirectoryAsync(true, dir => WithTuiAsync(dir, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "first", 2).ConfigureAwait(false);
                MuxAssert.AreEqual("by first", Work(dir), "turn wrote");
                Submit(backend, app, "/undo --conversation");
                await WaitUntilAsync(() => app.BuildSnapshot().ConversationHistory.Count == 0 && Work(dir) == "start", "undone").ConfigureAwait(false);
                Submit(backend, app, "/redo");
                await WaitUntilAsync(() => app.BuildSnapshot().ConversationHistory.Count == 2 && Work(dir) == "by first", "redone").ConfigureAwait(false);
                MuxAssert.AreEqual("user:first|assistant:Echo: first", Describe(app.BuildSnapshot().ConversationHistory), "conversation back");
            })));
            add("TuiGitPlainUndoKeepsConversation", "In git, plain /undo restores files only", (CancellationToken ct) => InDirectoryAsync(true, dir => WithTuiAsync(dir, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "first", 2).ConfigureAwait(false);
                Submit(backend, app, "/undo");
                await WaitUntilAsync(() => Work(dir) == "start", "files undone").ConfigureAwait(false);
                MuxAssert.AreEqual(2, app.BuildSnapshot().ConversationHistory.Count, "conversation kept");
            })));
            add("TuiGitRetryRestoresFiles", "In git, /retry restores the files before rerunning, so the rerun starts from the old tree", (CancellationToken ct) => InDirectoryAsync(true, dir => WithTuiAsync(dir, async (app, backend, manager, store, prompts, seen) =>
            {
                await TurnAsync(app, backend, "first", 2).ConfigureAwait(false);
                await TurnAsync(app, backend, "second", 4).ConfigureAwait(false);
                MuxAssert.AreEqual("by second", Work(dir), "second wrote");
                Submit(backend, app, "/retry second, again");
                await WaitUntilAsync(() => prompts.Count == 3 && app.BuildSnapshot().ConversationHistory.Count == 4, "rerun").ConfigureAwait(false);
                MuxAssert.AreEqual("by first", seen[2], "the rerun saw the tree from before the second turn");
                MuxAssert.Contains("files and conversation restored", Join(app.TranscriptSnapshot()), "notice");
                MuxAssert.AreEqual("by second, again", Work(dir), "rerun wrote");
            })));
        }

        #endregion

        #region Private-Methods

        private static async Task WithTuiAsync(string? gitDir, Func<MuxTuiApp, HeadlessBackend, JobManager, SessionStore, List<string>, List<string>, Task> body)
        {
            string storeDir = Path.Combine(Path.GetTempPath(), "mux-tui-retry-" + Guid.NewGuid().ToString("N"));
            List<string> prompts = new List<string>();
            List<string> seen = new List<string>();
            async IAsyncEnumerable<AgentEvent> Runner(Job job, string prompt, [EnumeratorCancellation] CancellationToken ct)
            {
                await Task.CompletedTask.ConfigureAwait(false);
                lock (prompts) prompts.Add(prompt);
                if (gitDir != null)
                {
                    lock (seen) seen.Add(Work(gitDir));
                    SetWork(gitDir, "by " + prompt);
                }

                yield return new AssistantTextEvent { Text = "Echo: " + prompt };
                yield return new RunCompletedEvent { RunId = Guid.NewGuid().ToString("N"), Status = "completed", IterationsCompleted = 1, DurationMs = 1 };
            }

            try
            {
                SessionStore store = new SessionStore(storeDir);
                CheckpointManager? checkpoints = gitDir == null ? null : new CheckpointManager(new GitCheckpointService(gitDir));
                await using JobManager manager = new JobManager(Runner, maxConcurrency: 1);
                HeadlessBackend backend = new HeadlessBackend(120, 30);
                using MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove, store, "ep", "model", checkpointManager: checkpoints, workingDirectory: gitDir ?? storeDir);
                await body(app, backend, manager, store, prompts, seen).ConfigureAwait(false);
            }
            finally
            {
                TryDelete(storeDir);
            }
        }

        private static async Task TurnAsync(MuxTuiApp app, HeadlessBackend backend, string prompt, int expectedCount)
        {
            Submit(backend, app, prompt);
            await WaitUntilAsync(() => app.BuildSnapshot().ConversationHistory.Count == expectedCount, "turn '" + prompt + "'").ConfigureAwait(false);
        }

        private static void Submit(HeadlessBackend backend, MuxTuiApp app, string prompt)
        {
            backend.FeedInput(prompt + "\r");
            app.PumpInputOnce();
        }

        private static string Join(IReadOnlyList<string> lines)
        {
            return string.Join("\n", lines);
        }

        #endregion
    }
}
