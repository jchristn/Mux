namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// Touchstone suite for the composer's readline word chords Alt+B, Alt+F, and Alt+D, sent as ESC b, ESC f, and
    /// ESC d. macOS Terminal sends ESC b and ESC f for Option+Left and Option+Right by default.
    /// </summary>
    public static class ComposerWordChordSuite
    {
        private const string SuiteId = "ComposerWordChords";
        private const char Esc = (char)27;

        /// <summary>
        /// Builds the composer word-chord suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the word-chord cases. Never null.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Composer readline word chords (Alt+B, Alt+F, Alt+D)",
                new List<TestCaseDescriptor>
                {
                    Case("AltBMovesToPreviousWordStart", "Alt+B (ESC b, macOS Terminal Option+Left) moves to the previous word start", async (CancellationToken ct) =>
                    {
                        string text = await TypeAsync("hello world" + Esc + "b" + "X").ConfigureAwait(false);
                        MuxAssert.AreEqual("hello Xworld", text, "caret jumped to the start of the last word");
                    }),

                    Case("AltBRepeatsAcrossWords", "Repeated Alt+B walks back one word at a time", async (CancellationToken ct) =>
                    {
                        string text = await TypeAsync("one two three" + Esc + "b" + Esc + "b" + "X").ConfigureAwait(false);
                        MuxAssert.AreEqual("one Xtwo three", text, "two presses moved back two words");
                    }),

                    Case("AltFMovesToNextWordEnd", "Alt+F (ESC f, macOS Terminal Option+Right) moves past the next word", async (CancellationToken ct) =>
                    {
                        // Ctrl+A to the line start, then Alt+F past "hello".
                        string text = await TypeAsync("hello world" + (char)0x01 + Esc + "f" + "X").ConfigureAwait(false);
                        MuxAssert.AreEqual("helloX world", text, "caret jumped to the end of the first word");
                    }),

                    Case("AltBThenAltFRoundTrips", "Alt+B then Alt+F returns to the end of the word", async (CancellationToken ct) =>
                    {
                        string text = await TypeAsync("hello world" + Esc + "b" + Esc + "f" + "!").ConfigureAwait(false);
                        MuxAssert.AreEqual("hello world!", text, "caret back at the end of the line");
                    }),

                    Case("AltDDeletesNextWord", "Alt+D (ESC d) deletes the word after the caret", async (CancellationToken ct) =>
                    {
                        string text = await TypeAsync("hello world" + (char)0x01 + Esc + "d").ConfigureAwait(false);
                        MuxAssert.AreEqual(" world", text, "first word removed");
                    }),

                    Case("AltBAtStartIsNoOp", "Alt+B with the caret at the start inserts nothing", async (CancellationToken ct) =>
                    {
                        string text = await TypeAsync("hello" + (char)0x01 + Esc + "b" + "X").ConfigureAwait(false);
                        MuxAssert.AreEqual("Xhello", text, "caret stayed at the start and no letter was inserted");
                    }),

                    Case("CtrlBStillTogglesNotMoves", "Ctrl+B is not treated as a word move", async (CancellationToken ct) =>
                    {
                        string text = await TypeAsync("hello world" + (char)0x02 + "X").ConfigureAwait(false);
                        MuxAssert.AreEqual("hello worldX", text, "caret did not move");
                    })
                });
        }

        #region Helpers

        private static TestCaseDescriptor Case(string id, string name, Func<CancellationToken, Task> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, body);
        }

        private static async Task<string> TypeAsync(string input)
        {
            HeadlessBackend backend = new HeadlessBackend(100, 24);
            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 2))
            using (MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove))
            {
                backend.FeedInput(input);
                app.PumpInputOnce();
                return app.ComposerText;
            }
        }

        private static async IAsyncEnumerable<AgentEvent> EchoRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new AssistantTextEvent { Text = "Echo: " + prompt };
            yield return new RunCompletedEvent { RunId = Guid.NewGuid().ToString("N"), Status = "completed", IterationsCompleted = 1, DurationMs = 1 };
        }

        #endregion
    }
}
