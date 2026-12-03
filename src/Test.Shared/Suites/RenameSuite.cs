namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Sessions;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// Touchstone suite for /rename (alias /title): naming the active session pins its title in the store and shows
    /// it in the terminal tab; --reset unpins it and restores the tab; resume and renames from other surfaces carry
    /// the name to the tab; and a terminal save never overwrites a pinned title. Positive and negative paths.
    /// </summary>
    public static class RenameSuite
    {
        private const string SuiteId = "Rename";

        /// <summary>
        /// Builds the rename suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for /rename cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "/rename: session name and terminal tab title",
                new List<TestCaseDescriptor>
                {
                    // ---- Store merge rule (core) ----
                    Case("PinnedTitleSurvivesUnpinnedSave", "A save without a pin keeps the stored pinned title", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await store.SaveAsync(new SessionSnapshot { Id = "s", Title = "My name", TitlePinned = true }, ct).ConfigureAwait(false);
                            SessionSnapshot persisted = await new SessionService(store).PersistConversationAsync(new SessionSnapshot { Id = "s", Title = "mux · model" }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("My name", persisted.Title, "pinned title kept");
                            MuxAssert.IsTrue(persisted.TitlePinned, "still pinned");
                        }).ConfigureAwait(false);
                    }),

                    Case("PinnedSaveReplacesTitle", "A save that carries a pin is a rename and replaces the title", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await store.SaveAsync(new SessionSnapshot { Id = "s", Title = "Old", TitlePinned = true }, ct).ConfigureAwait(false);
                            SessionSnapshot persisted = await new SessionService(store).PersistConversationAsync(new SessionSnapshot { Id = "s", Title = "New", TitlePinned = true }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("New", persisted.Title, "pinned save wins");
                        }).ConfigureAwait(false);
                    }),

                    Case("UnpinnedTitleStillUpdates", "Without a pin, a save's title replaces the stored one as before", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await store.SaveAsync(new SessionSnapshot { Id = "s", Title = "Old" }, ct).ConfigureAwait(false);
                            SessionSnapshot persisted = await new SessionService(store).PersistConversationAsync(new SessionSnapshot { Id = "s", Title = "New" }, ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("New", persisted.Title, "unpinned title replaced");
                            MuxAssert.IsFalse(persisted.TitlePinned, "not pinned");
                        }).ConfigureAwait(false);
                    }),

                    // ---- /rename in the terminal ----
                    Case("RenameSetsSessionAndTab", "/rename pins the session title, sets the tab, and survives the next turn's save", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                            using (MuxTuiApp app = NewApp(store, out HeadlessBackend backend, manager))
                            {
                                MuxAssert.IsNull(app.TerminalTitle, "no title before a rename");
                                Submit(backend, app, "/rename Release prep");
                                await WaitUntilAsync(() => app.TerminalTitle == "Release prep", ct).ConfigureAwait(false);

                                SessionSnapshot? renamed = await store.LoadAsync(manager.SessionId, ct).ConfigureAwait(false);
                                MuxAssert.IsNotNull(renamed, "session persisted");
                                MuxAssert.AreEqual("Release prep", renamed!.Title, "session renamed");
                                MuxAssert.IsTrue(renamed.TitlePinned, "title pinned");

                                Submit(backend, app, "hello");
                                await app.DrainProjectorsAsync().ConfigureAwait(false);
                                await app.SaveSessionAsync().ConfigureAwait(false);
                                SessionSnapshot? saved = await store.LoadAsync(manager.SessionId, ct).ConfigureAwait(false);
                                MuxAssert.AreEqual("Release prep", saved!.Title, "a later save keeps the name");
                                MuxAssert.Contains("Renamed to \"Release prep\"", Join(app.TranscriptSnapshot()), "confirmation shown");
                            }
                        }).ConfigureAwait(false);
                    }),

                    Case("TitleAlias", "/title is an alias for /rename", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                            using (MuxTuiApp app = NewApp(store, out HeadlessBackend backend, manager))
                            {
                                Submit(backend, app, "/title Bugfix");
                                await WaitUntilAsync(() => app.TerminalTitle == "Bugfix", ct).ConfigureAwait(false);
                                MuxAssert.AreEqual("Bugfix", app.TerminalTitle, "alias renamed");
                            }
                        }).ConfigureAwait(false);
                    }),

                    Case("ResetRestoresTab", "/rename --reset unpins the name and restores the terminal's own title", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                            using (MuxTuiApp app = NewApp(store, out HeadlessBackend backend, manager))
                            {
                                Submit(backend, app, "/rename Temporary");
                                await WaitUntilAsync(() => app.TerminalTitle == "Temporary", ct).ConfigureAwait(false);
                                Submit(backend, app, "/rename --reset");
                                await WaitUntilAsync(() => app.TerminalTitle == null, ct).ConfigureAwait(false);

                                SessionSnapshot? reset = await store.LoadAsync(manager.SessionId, ct).ConfigureAwait(false);
                                MuxAssert.IsFalse(reset!.TitlePinned, "unpinned");
                                MuxAssert.Contains("Session name cleared", Join(app.TranscriptSnapshot()), "confirmation shown");
                            }
                        }).ConfigureAwait(false);
                    }),

                    Case("NoStoreSetsTabOnly", "Without session persistence, /rename sets only the tab and says so", async (CancellationToken ct) =>
                    {
                        HeadlessBackend backend = new HeadlessBackend(100, 24);
                        await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                        using (MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove))
                        {
                            Submit(backend, app, "/rename Scratch");
                            await WaitUntilAsync(() => app.TerminalTitle == "Scratch", ct).ConfigureAwait(false);
                            MuxAssert.Contains("Session persistence is disabled", Join(app.TranscriptSnapshot()), "explains the limit");
                        }
                    }),

                    Case("BareRenamePrompts", "A bare /rename asks for the name", async (CancellationToken ct) =>
                    {
                        HeadlessBackend backend = new HeadlessBackend(100, 24);
                        await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                        using (MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove))
                        {
                            Submit(backend, app, "/rename");
                            Submit(backend, app, "Typed name");
                            await WaitUntilAsync(() => app.TerminalTitle == "Typed name", ct).ConfigureAwait(false);
                            MuxAssert.AreEqual("Typed name", app.TerminalTitle, "prompt answer used");
                        }
                    }),

                    Case("ControlCharactersStripped", "Escape and bell characters in a stored name never reach the tab title", async (CancellationToken ct) =>
                    {
                        await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                        using (MuxTuiApp app = new MuxTuiApp(new HeadlessBackend(100, 24), manager, "demo", ApprovalPolicyEnum.AutoApprove))
                        {
                            // A name written by another surface is not filtered by the terminal's input parser.
                            app.RestoreSession(SessionResumeService.Resume(new SessionSnapshot { Id = "x", Title = "A\u001b]0;evil\u0007B", TitlePinned = true }));
                            string title = app.TerminalTitle!;
                            MuxAssert.IsNotNull(title, "title set");
                            MuxAssert.IsFalse(title.Contains('\u001b'), "no ESC");
                            MuxAssert.IsFalse(title.Contains('\u0007'), "no BEL");
                            MuxAssert.AreEqual("A]0;evilB", title, "only the control characters removed");
                        }
                    }),

                    // ---- The tab follows the active session ----
                    Case("ResumeAppliesPinnedName", "Resuming a named session shows its name; resuming an unnamed one restores the tab", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                            using (MuxTuiApp app = NewApp(store, out HeadlessBackend backend, manager))
                            {
                                app.RestoreSession(SessionResumeService.Resume(new SessionSnapshot { Id = "named", Title = "Named one", TitlePinned = true }));
                                MuxAssert.AreEqual("Named one", app.TerminalTitle, "pinned name shown");

                                app.RestoreSession(SessionResumeService.Resume(new SessionSnapshot { Id = "auto", Title = "Auto title" }));
                                MuxAssert.IsNull(app.TerminalTitle, "an automatic title is not shown");
                            }
                        }).ConfigureAwait(false);
                    }),

                    Case("RenameElsewhereFollows", "A rename on another surface reaches the tab through the store watcher", async (CancellationToken ct) =>
                    {
                        await WithStoreAsync(async (SessionStore store) =>
                        {
                            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                            using (MuxTuiApp app = NewApp(store, out HeadlessBackend backend, manager))
                            {
                                await app.SaveSessionAsync().ConfigureAwait(false);
                                await new SessionManager(store).RenameAsync(manager.SessionId, "From desktop", ct).ConfigureAwait(false);
                                await WaitUntilAsync(() => app.TerminalTitle == "From desktop", ct).ConfigureAwait(false);
                                MuxAssert.AreEqual("From desktop", app.TerminalTitle, "tab follows the rename");
                            }
                        }).ConfigureAwait(false);
                    }),
                });
        }

        #region Helpers

        private static TestCaseDescriptor Case(string id, string name, Func<CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, body);
        }

        private static async Task WithStoreAsync(Func<SessionStore, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-rename-" + Guid.NewGuid().ToString("N"));
            try
            {
                await body(new SessionStore(dir)).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(dir))
                    {
                        Directory.Delete(dir, true);
                    }
                }
                catch (IOException)
                {
                }
            }
        }

        private static MuxTuiApp NewApp(SessionStore store, out HeadlessBackend backend, JobManager manager)
        {
            backend = new HeadlessBackend(100, 24);
            return new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove, store, "ep", "model");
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

        private static async IAsyncEnumerable<AgentEvent> EchoRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new AssistantTextEvent { Text = "Echo: " + prompt };
            yield return new RunCompletedEvent { RunId = Guid.NewGuid().ToString("N"), Status = "completed", IterationsCompleted = 1, DurationMs = 1 };
        }

        private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
        {
            using (CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
            {
                while (!condition())
                {
                    await Task.Delay(10, linked.Token).ConfigureAwait(false);
                }
            }
        }

        #endregion
    }
}
