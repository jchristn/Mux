namespace Test.Shared.Suites.RetryRewind
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Checkpoints;
    using Mux.Core.Models;
    using static Test.Shared.Suites.RetryRewind.RetryTestSupport;

    /// <summary>
    /// <see cref="TurnRetryService"/>: which turn is cut, which prompt runs, and what happens to the files, with and
    /// without a git work tree.
    /// </summary>
    public static class TurnRetryServiceCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("NoGitRewindsConversationOnly", "Outside git, retry cuts the last turn and reruns its prompt, saying files were not available", async (CancellationToken ct) =>
            {
                TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(TwoTurns(), new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.IsTrue(plan.CanRetry, "retryable");
                MuxAssert.AreEqual("two", plan.Prompt, "prompt");
                MuxAssert.AreEqual("two", plan.OriginalPrompt, "original");
                MuxAssert.AreEqual("user:one|assistant:a1", Describe(plan.Conversation), "cut");
                MuxAssert.AreEqual(2, plan.Removed.Count, "removed");
                MuxAssert.IsFalse(plan.FilesAvailable, "no files");
                MuxAssert.IsFalse(plan.FilesRestored, "not restored");
            });
            add("EditedPromptWins", "Edited text replaces the prompt, trimmed, and the original is still reported", async (CancellationToken ct) =>
            {
                TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(TwoTurns(), new TurnRetryRequest { EditedPrompt = "  two, but shorter  " }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("two, but shorter", plan.Prompt, "edited");
                MuxAssert.AreEqual("two", plan.OriginalPrompt, "original");
            });
            add("BlankEditIsIgnored", "Blank edited text reruns the original", async (CancellationToken ct) =>
            {
                TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(TwoTurns(), new TurnRetryRequest { EditedPrompt = "   " }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("two", plan.Prompt, "original");
            });
            add("NothingToRetry", "An empty conversation with no marker cannot retry and changes nothing", async (CancellationToken ct) =>
            {
                TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(new List<ConversationMessage>(), new TurnRetryRequest { EditedPrompt = "x" }, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(plan.CanRetry, "not retryable");
                MuxAssert.AreEqual(string.Empty, plan.Prompt, "no prompt");
            });
            add("OriginMessagesStayInTurn", "A verify hand-back inside the last turn is cut with it, and the typed prompt reruns", async (CancellationToken ct) =>
            {
                List<ConversationMessage> history = new List<ConversationMessage> { User("one"), Assistant("a1"), User("fix the test"), ToolCallRequest("c1"), Tool("c1", "ok"), Assistant("done"), User("verify failed", ConversationMessageOrigins.Verify), Assistant("fixed") };
                TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(history, new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.AreEqual("fix the test", plan.Prompt, "typed prompt");
                MuxAssert.AreEqual(2, plan.Conversation.Count, "cut at the typed prompt");
                MuxAssert.AreEqual(6, plan.Removed.Count, "whole turn removed");
            });
            add("MarkerCancelledTurn", "A marker at the end of the conversation reruns a cancelled turn without cutting anything", async (CancellationToken ct) =>
            {
                List<ConversationMessage> history = TwoTurns();
                TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(history, new TurnRetryRequest { LastTurn = new TurnMarker("three (cancelled)", 4) }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("three (cancelled)", plan.Prompt, "cancelled prompt");
                MuxAssert.AreEqual(4, plan.Conversation.Count, "nothing cut");
                MuxAssert.AreEqual(0, plan.Removed.Count, "nothing removed");
            });
            add("MarkerTypedPrompt", "A marker that fits reruns the typed prompt rather than the expanded one", async (CancellationToken ct) =>
            {
                List<ConversationMessage> history = new List<ConversationMessage> { User("one"), Assistant("a1"), User("look at @a.txt\n--- a.txt ---\nbody"), Assistant("a2") };
                TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(history, new TurnRetryRequest { LastTurn = new TurnMarker("look at @a.txt", 2) }, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("look at @a.txt", plan.Prompt, "typed");
                MuxAssert.AreEqual(2, plan.Conversation.Count, "cut");
            });
            add("StaleMarkerIgnored", "A marker that no longer fits (a later turn, a non-user message, past the end, blank) is ignored", async (CancellationToken ct) =>
            {
                List<ConversationMessage> history = TwoTurns();
                TurnMarker[] stale = { new TurnMarker("one", 0), new TurnMarker("x", 1), new TurnMarker("x", 9), new TurnMarker(" ", 2) };
                foreach (TurnMarker marker in stale)
                {
                    TurnRetryPlan plan = await new TurnRetryService(null).PrepareAsync(history, new TurnRetryRequest { LastTurn = marker }, ct).ConfigureAwait(false);
                    MuxAssert.AreEqual("two", plan.Prompt, "conversation decides for marker at " + marker.ConversationLength);
                    MuxAssert.AreEqual(2, plan.Conversation.Count, "cut at the last turn for marker at " + marker.ConversationLength);
                }
            });
            add("InputNotModified", "Preparing a retry leaves the conversation passed in alone", async (CancellationToken ct) =>
            {
                List<ConversationMessage> history = TwoTurns();
                await new TurnRetryService(null).PrepareAsync(history, new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4, history.Count, "untouched");
            });
            add("RetryNullArgumentsThrow", "PrepareAsync rejects null arguments", async (CancellationToken ct) =>
            {
                TurnRetryService service = new TurnRetryService(null);
                await MuxAssert.ThrowsAsync<ArgumentNullException>(() => service.PrepareAsync(null!, new TurnRetryRequest(), ct), "conversation").ConfigureAwait(false);
                await MuxAssert.ThrowsAsync<ArgumentNullException>(() => service.PrepareAsync(TwoTurns(), null!, ct), "request").ConfigureAwait(false);
            });
            add("GitRestoresFiles", "In git, retry restores the last turn's files when the checkpoint matches", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("two", 2, ct).ConfigureAwait(false);
                SetWork(dir, "turn two wrote this");
                TurnRetryPlan plan = await new TurnRetryService(manager).PrepareAsync(TwoTurns(), new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.IsTrue(plan.FilesAvailable, "available");
                MuxAssert.IsTrue(plan.FilesRestored, "restored");
                MuxAssert.AreEqual("two", plan.RestoredLabel, "label");
                MuxAssert.AreEqual("start", Work(dir), "file back");
            }));
            add("GitMismatchSkipsFiles", "In git, a checkpoint from a different turn is left alone and reported", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("one", 0, ct).ConfigureAwait(false);
                SetWork(dir, "kept");
                TurnRetryPlan plan = await new TurnRetryService(manager).PrepareAsync(TwoTurns(), new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.IsTrue(plan.FilesSkipped, "skipped");
                MuxAssert.IsFalse(plan.FilesRestored, "not restored");
                MuxAssert.AreEqual("kept", Work(dir), "files untouched");
                MuxAssert.IsTrue(manager.CanUndo, "checkpoint still there");
            }));
            add("GitUnknownLengthRestores", "In git, a checkpoint with an unknown length is trusted", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("legacy", ct).ConfigureAwait(false);
                SetWork(dir, "changed");
                TurnRetryPlan plan = await new TurnRetryService(manager).PrepareAsync(TwoTurns(), new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.IsTrue(plan.FilesRestored, "restored");
                MuxAssert.AreEqual("start", Work(dir), "file back");
            }));
            add("GitNoCheckpoint", "In git with no checkpoint, the conversation rewinds and the files stay", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                SetWork(dir, "mine");
                TurnRetryPlan plan = await new TurnRetryService(new CheckpointManager(new GitCheckpointService(dir))).PrepareAsync(TwoTurns(), new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.IsTrue(plan.CanRetry, "retryable");
                MuxAssert.IsTrue(plan.FilesAvailable, "available");
                MuxAssert.IsFalse(plan.FilesRestored || plan.FilesSkipped, "neither restored nor skipped");
                MuxAssert.AreEqual("mine", Work(dir), "untouched");
            }));
            add("GitRestoreFilesFalse", "RestoreFiles false leaves the files and the checkpoint alone", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("two", 2, ct).ConfigureAwait(false);
                SetWork(dir, "keep");
                TurnRetryPlan plan = await new TurnRetryService(manager).PrepareAsync(TwoTurns(), new TurnRetryRequest { RestoreFiles = false }, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(plan.FilesRestored, "not restored");
                MuxAssert.AreEqual("keep", Work(dir), "untouched");
                MuxAssert.IsTrue(manager.CanUndo, "checkpoint kept");
            }));
            add("GitNothingToRetryKeepsFiles", "When there is no turn to retry, the files are not touched even with a checkpoint", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("x", 0, ct).ConfigureAwait(false);
                SetWork(dir, "keep");
                TurnRetryPlan plan = await new TurnRetryService(manager).PrepareAsync(new List<ConversationMessage>(), new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.IsFalse(plan.CanRetry, "nothing");
                MuxAssert.AreEqual("keep", Work(dir), "untouched");
            }));
            add("GitRetryThenRedoUnavailable", "After a retry restores files, the new turn's checkpoint clears redo", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("two", 2, ct).ConfigureAwait(false);
                SetWork(dir, "v2");
                TurnRetryPlan plan = await new TurnRetryService(manager).PrepareAsync(TwoTurns(), new TurnRetryRequest(), ct).ConfigureAwait(false);
                MuxAssert.IsTrue(manager.CanRedo, "redo right after the restore");
                await manager.RecordAsync(plan.Prompt, plan.Conversation.Count, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(manager.CanRedo, "cleared by the new turn");
            }));
        }

        #endregion
    }
}
