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
    /// <see cref="CheckpointManager"/> with the conversation: recording the length, undoing files and conversation, and
    /// redo handing the cut messages back. Each case runs in a throwaway git repository.
    /// </summary>
    public static class CheckpointRewindCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add)
        {
            add("RecordKeepsLength", "A recorded checkpoint carries the conversation length; the old overload records unknown", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("old", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(Checkpoint.UnknownConversationLength, manager.NextUndo!.ConversationLength, "old overload");
                await manager.RecordAsync("new", 6, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(6, manager.NextUndo!.ConversationLength, "new overload");
                MuxAssert.AreEqual("new", manager.NextUndo.Label, "label");
            }));
            add("NextUndoEmpty", "NextUndo is null with nothing recorded", (CancellationToken ct) => InDirectoryAsync(true, dir =>
            {
                MuxAssert.IsNull(new CheckpointManager(new GitCheckpointService(dir)).NextUndo, "nothing recorded");
                return Task.CompletedTask;
            }));
            add("UndoWithConversationCutsBoth", "Undo with the conversation restores the files and cuts at the recorded length", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                List<ConversationMessage> history = new List<ConversationMessage> { User("one"), Assistant("a1") };
                await manager.RecordAsync("two", history.Count, ct).ConfigureAwait(false);
                SetWork(dir, "after two");
                history.Add(User("two"));
                history.Add(Assistant("a2"));

                TurnRewindResult result = await manager.UndoWithConversationAsync(history, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("two", result.Restored!.Label, "restored");
                MuxAssert.AreEqual("start", Work(dir), "file restored");
                MuxAssert.AreEqual("user:one|assistant:a1", Describe(result.Conversation), "conversation cut");
                MuxAssert.AreEqual("user:two|assistant:a2", Describe(result.Removed), "removed");
                MuxAssert.AreEqual(4, history.Count, "input untouched");
                MuxAssert.IsTrue(manager.CanRedo, "redo available");
            }));
            add("RedoAfterRewindReturnsTail", "Redo after an undo with the conversation restores the files and hands back the cut messages", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                List<ConversationMessage> history = new List<ConversationMessage> { User("one"), Assistant("a1") };
                await manager.RecordAsync("two", 2, ct).ConfigureAwait(false);
                SetWork(dir, "after two");
                history.Add(User("two"));
                history.Add(Assistant("a2"));
                TurnRewindResult rewound = await manager.UndoWithConversationAsync(history, ct).ConfigureAwait(false);

                Checkpoint? redone = await manager.RedoAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual("after two", Work(dir), "file redone");
                MuxAssert.AreEqual("user:two|assistant:a2", Describe(redone!.RedoConversation), "tail handed back");
                List<ConversationMessage> rebuilt = new List<ConversationMessage>(rewound.Conversation);
                rebuilt.AddRange(redone.RedoConversation);
                MuxAssert.AreEqual(Describe(history), Describe(rebuilt), "conversation whole again");
                MuxAssert.AreEqual(2, manager.NextUndo!.ConversationLength, "the undo entry keeps the turn's length");
            }));
            add("UndoRedoUndoAgain", "Undo, redo, and undo again with the conversation lands at the same place", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                List<ConversationMessage> history = TwoTurns();
                await manager.RecordAsync("two", 2, ct).ConfigureAwait(false);
                SetWork(dir, "after two");
                TurnRewindResult first = await manager.UndoWithConversationAsync(history, ct).ConfigureAwait(false);
                Checkpoint? redone = await manager.RedoAsync(ct).ConfigureAwait(false);
                List<ConversationMessage> rebuilt = new List<ConversationMessage>(first.Conversation);
                rebuilt.AddRange(redone!.RedoConversation);
                TurnRewindResult second = await manager.UndoWithConversationAsync(rebuilt, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(Describe(first.Conversation), Describe(second.Conversation), "same cut");
                MuxAssert.AreEqual("start", Work(dir), "same files");
            }));
            add("FilesOnlyUndoKeepsConversation", "A files-only undo leaves nothing for redo to append", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("t", 2, ct).ConfigureAwait(false);
                SetWork(dir, "changed");
                await manager.UndoAsync(ct).ConfigureAwait(false);
                Checkpoint? redone = await manager.RedoAsync(ct).ConfigureAwait(false);
                MuxAssert.AreEqual(0, redone!.RedoConversation.Count, "no messages");
                MuxAssert.AreEqual(2, redone.ConversationLength, "length carried through");
                MuxAssert.AreEqual("changed", Work(dir), "files redone");
            }));
            add("UndoWithConversationNothing", "With nothing to undo, the conversation comes back unchanged", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                TurnRewindResult result = await manager.UndoWithConversationAsync(TwoTurns(), ct).ConfigureAwait(false);
                MuxAssert.IsNull(result.Restored, "nothing restored");
                MuxAssert.AreEqual(4, result.Conversation.Count, "unchanged");
                MuxAssert.AreEqual(0, result.Removed.Count, "nothing removed");
            }));
            add("UndoUnknownLengthFallsBack", "A checkpoint with an unknown length cuts at the last turn start", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("legacy", ct).ConfigureAwait(false);
                TurnRewindResult result = await manager.UndoWithConversationAsync(TwoTurns(), ct).ConfigureAwait(false);
                MuxAssert.AreEqual("user:one|assistant:a1", Describe(result.Conversation), "cut at the last turn");
            }));
            add("UndoCancelledTurnCutsNothing", "Undoing a turn that never reached the conversation restores files and cuts nothing", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                List<ConversationMessage> history = TwoTurns();
                await manager.RecordAsync("cancelled", history.Count, ct).ConfigureAwait(false);
                SetWork(dir, "half done");
                TurnRewindResult result = await manager.UndoWithConversationAsync(history, ct).ConfigureAwait(false);
                MuxAssert.AreEqual(4, result.Conversation.Count, "nothing cut");
                MuxAssert.AreEqual("start", Work(dir), "files restored");
            }));
            add("TwoTurnsUndoTwice", "Two undos with the conversation walk back two turns, and two redos walk forward", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                List<ConversationMessage> history = new List<ConversationMessage>();
                await manager.RecordAsync("one", history.Count, ct).ConfigureAwait(false);
                SetWork(dir, "v1");
                history.Add(User("one"));
                history.Add(Assistant("a1"));
                await manager.RecordAsync("two", history.Count, ct).ConfigureAwait(false);
                SetWork(dir, "v2");
                history.Add(User("two"));
                history.Add(Assistant("a2"));

                TurnRewindResult back1 = await manager.UndoWithConversationAsync(history, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("v1", Work(dir), "first undo");
                TurnRewindResult back2 = await manager.UndoWithConversationAsync(back1.Conversation, ct).ConfigureAwait(false);
                MuxAssert.AreEqual("start", Work(dir), "second undo");
                MuxAssert.AreEqual(0, back2.Conversation.Count, "empty conversation");

                List<ConversationMessage> current = new List<ConversationMessage>(back2.Conversation);
                current.AddRange((await manager.RedoAsync(ct).ConfigureAwait(false))!.RedoConversation);
                MuxAssert.AreEqual("v1", Work(dir), "first redo");
                MuxAssert.AreEqual("user:one|assistant:a1", Describe(current), "first redo conversation");
                current.AddRange((await manager.RedoAsync(ct).ConfigureAwait(false))!.RedoConversation);
                MuxAssert.AreEqual("v2", Work(dir), "second redo");
                MuxAssert.AreEqual(Describe(history), Describe(current), "whole again");
            }));
            add("RecordAfterRewindClearsRedo", "Recording a new turn after a rewind clears the redo stack", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await manager.RecordAsync("t", 2, ct).ConfigureAwait(false);
                await manager.UndoWithConversationAsync(TwoTurns(), ct).ConfigureAwait(false);
                MuxAssert.IsTrue(manager.CanRedo, "redo before");
                await manager.RecordAsync("retry", 2, ct).ConfigureAwait(false);
                MuxAssert.IsFalse(manager.CanRedo, "redo cleared");
            }));
            add("UndoWithConversationNullThrows", "Undo with the conversation rejects a null conversation", (CancellationToken ct) => InDirectoryAsync(true, async dir =>
            {
                CheckpointManager manager = new CheckpointManager(new GitCheckpointService(dir));
                await MuxAssert.ThrowsAsync<ArgumentNullException>(() => manager.UndoWithConversationAsync(null!, ct), "null").ConfigureAwait(false);
            }));
        }

        #endregion
    }
}
