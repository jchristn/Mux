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
    /// Touchstone suite for the terminal's "Jump to bottom" control: when it shows, and that a click or Ctrl+End
    /// returns the transcript to the newest output. Runs headless.
    /// </summary>
    public static class TuiJumpToBottomSuite
    {
        private const string SuiteId = "TuiJumpToBottom";
        private const string Label = "↓ Jump to bottom";
        private const string CtrlEnd = "\x1b[1;5F";
        private const int Height = 24;

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the jump-to-bottom cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Terminal jump-to-bottom control",
                new List<TestCaseDescriptor>
                {
                    Case("ClickCollapsed", "Without the sidebar, scrolling up shows the control and clicking it returns to the bottom", 80, (HeadlessBackend backend, MuxTuiApp app) => VerifyClick(backend, app, 80)),
                    Case("ClickExpanded", "With the sidebar, scrolling up shows the control and clicking it returns to the bottom", 140, (HeadlessBackend backend, MuxTuiApp app) => VerifyClick(backend, app, 140)),

                    Case("CtrlEnd", "Ctrl+End returns to the bottom and plain End does not", 140, (HeadlessBackend backend, MuxTuiApp app) =>
                    {
                        ScrollUp(backend, app);
                        Feed(backend, app, "\x1b[F");
                        MuxAssert.Contains(Label, Footer(app, 140), "plain End stays with the composer");
                        Feed(backend, app, CtrlEnd);
                        MuxAssert.IsFalse(Footer(app, 140).Contains(Label, StringComparison.Ordinal), "hidden after Ctrl+End");
                        MuxAssert.Contains("filler 99", app.RenderRegion("transcript", 100, 20), "newest line visible");
                    }),

                    Case("CountsNewLines", "Output that arrives while scrolled up is counted on the control only", 140, (HeadlessBackend backend, MuxTuiApp app) =>
                    {
                        ScrollUp(backend, app);
                        MuxAssert.IsFalse(Footer(app, 140).Contains("new line", StringComparison.Ordinal), "no count before new output");
                        ((ITuiShell)app).WriteNotice("late one");
                        app.RenderOnce();
                        MuxAssert.Contains("1 new line ", Footer(app, 140), "singular count");
                        ((ITuiShell)app).WriteNotice("late two");
                        app.RenderOnce();
                        MuxAssert.Contains("2 new lines", Footer(app, 140), "plural count");
                        MuxAssert.IsFalse(app.RenderRegion("transcript", 100, 20).Contains("new below", StringComparison.Ordinal), "the built-in badge is off");
                    }),

                    Case("WheelOverFooter", "The wheel over the footer scrolls the transcript", 140, (HeadlessBackend backend, MuxTuiApp app) =>
                    {
                        Feed(backend, app, Mouse(64, 5, FooterRow));
                        MuxAssert.Contains(Label, Footer(app, 140), "wheel up over the footer detaches");
                        Feed(backend, app, Mouse(65, 5, FooterRow));
                        MuxAssert.IsFalse(Footer(app, 140).Contains(Label, StringComparison.Ordinal), "wheel down over the footer returns");
                    }),

                    Case("SuggestionsKeepTheirRows", "Completion choices that wrap keep the control's row, and the control returns after them", 40, (HeadlessBackend backend, MuxTuiApp app) =>
                    {
                        ScrollUp(backend, app);
                        MuxAssert.Contains("Jump to bottom", Footer(app, 40), "shown on a narrow terminal");
                        Feed(backend, app, "/");
                        MuxAssert.IsFalse(Footer(app, 40).Contains("Jump to bottom", StringComparison.Ordinal), "yields to wrapped choices");
                        Feed(backend, app, "\u007f");
                        MuxAssert.Contains("Jump to bottom", Footer(app, 40), "returns when the choices close");
                    }),

                    Case("TinyWidths", "The control is cut to fit very narrow footers", 80, (HeadlessBackend backend, MuxTuiApp app) =>
                    {
                        ScrollUp(backend, app);
                        for (int width = 1; width < 30; width++)
                        {
                            MuxAssert.IsTrue(Footer(app, width).Length > 0, "renders at width " + width);
                        }
                    })
                });
        }

        #region Private-Methods

        // Rows from the bottom: composer, key hints, then the control's row.
        private const int FooterRow = Height - 3;

        private static TestCaseDescriptor Case(string id, string name, int width, Action<HeadlessBackend, MuxTuiApp> body)
        {
            return new TestCaseDescriptor(SuiteId, id, name, async (CancellationToken ct) =>
            {
                HeadlessBackend backend = new HeadlessBackend(width, Height);
                JobManager manager = new JobManager(IdleRunner, maxConcurrency: 1);
                await using (manager.ConfigureAwait(false))
                {
                    using (MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove))
                    {
                        app.Start();
                        for (int i = 0; i < 100; i++)
                        {
                            ((ITuiShell)app).WriteNotice("filler " + i);
                        }

                        app.RenderOnce();
                        MuxAssert.IsFalse(Footer(app, width).Contains("Jump to bottom", StringComparison.Ordinal), "hidden at the bottom");
                        body(backend, app);
                    }
                }
            });
        }

        private static void VerifyClick(HeadlessBackend backend, MuxTuiApp app, int width)
        {
            ScrollUp(backend, app);
            string row = Footer(app, width).Split('\n')[0];
            int column = row.IndexOf(Label, StringComparison.Ordinal);
            MuxAssert.IsTrue(column > 0, "control shown on the row above the hints");
            MuxAssert.Contains("CTRL+End", row, "chord shown");

            Feed(backend, app, Mouse(0, 0, FooterRow));
            MuxAssert.Contains(Label, Footer(app, width), "a click beside the control does nothing");

            Feed(backend, app, Mouse(0, column, FooterRow));
            MuxAssert.IsFalse(Footer(app, width).Contains(Label, StringComparison.Ordinal), "hidden after the click");
            MuxAssert.Contains("filler 99", app.RenderRegion("transcript", width, 20), "newest line visible");
        }

        private static void ScrollUp(HeadlessBackend backend, MuxTuiApp app)
        {
            Feed(backend, app, Mouse(64, 5, 5));
            Feed(backend, app, Mouse(64, 5, 5));
        }

        private static void Feed(HeadlessBackend backend, MuxTuiApp app, string input)
        {
            backend.FeedInput(input);
            app.PumpInputOnce();
            app.RenderOnce();
        }

        // An SGR mouse press at a zero-based cell: button 0 is the left button, 64 wheel up, 65 wheel down.
        private static string Mouse(int button, int x, int y) => "\x1b[<" + button + ";" + (x + 1) + ";" + (y + 1) + "M";

        private static string Footer(MuxTuiApp app, int width) => app.RenderRegion("footer", width, 2);

        private static async IAsyncEnumerable<AgentEvent> IdleRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield break;
        }

        #endregion
    }
}
