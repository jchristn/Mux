namespace Test.Shared.Suites
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Modals;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the terminal approval prompt's rule-saving choices: the options it offers with and without
    /// a suggested pattern, the answer each choice sends, and rendering at narrow widths.
    /// </summary>
    public static class ApprovalRulesTuiSuite
    {
        private const string SuiteId = "ApprovalRulesTui";

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "Terminal approval prompt: saving rules", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(SuiteId, "OptionsAndAnswers", "The prompt offers always-tool and, with a suggestion, always-pattern, each mapped to its answer", (CancellationToken ct) =>
                {
                    ToolApprovalModal plain = new ToolApprovalModal("write_file", 0);
                    MuxAssert.AreEqual(4, plain.OptionCount, "four options without a pattern");
                    MuxAssert.AreEqual("y", plain.ResponseFor(0), "approve");
                    MuxAssert.AreEqual("n", plain.ResponseFor(1), "deny");
                    MuxAssert.AreEqual("always", plain.ResponseFor(2), "session");
                    MuxAssert.AreEqual("always-tool", plain.ResponseFor(3), "save tool rule");
                    MuxAssert.AreEqual("n", plain.ResponseFor(4), "no pattern option without a suggestion");
                    MuxAssert.AreEqual("n", plain.ResponseFor(-1), "escape denies");

                    ToolApprovalModal withPattern = new ToolApprovalModal("run_process", 0, null, "dotnet test *");
                    MuxAssert.AreEqual(5, withPattern.OptionCount, "five options with a pattern");
                    MuxAssert.AreEqual("always-pattern:dotnet test *", withPattern.ResponseFor(4), "save pattern rule");
                    return Task.CompletedTask;
                }),

                new TestCaseDescriptor(SuiteId, "KeyboardSelectsPattern", "Arrowing to the last option and pressing Enter chooses always-pattern", async (CancellationToken ct) =>
                {
                    ToolApprovalModal modal = new ToolApprovalModal("run_process", 0, null, "npm run *");
                    ModalStack stack = new ModalStack();
                    stack.Push(modal);
                    modal.Render(new BufferSurface(new CellBuffer(100, 30)));
                    for (int i = 0; i < 4; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Down));
                    modal.HandleKey(KeyEvent.Special(KeyCode.Enter));
                    int index = (int)(await modal.Completion.ConfigureAwait(false))!;
                    MuxAssert.AreEqual(4, index, "last option");
                    MuxAssert.AreEqual("always-pattern:npm run *", modal.ResponseFor(index), "answer");
                }),

                new TestCaseDescriptor(SuiteId, "NarrowRender", "A long pattern renders without error on a narrow terminal", (CancellationToken ct) =>
                {
                    ToolApprovalModal modal = new ToolApprovalModal("run_process", 5, null, new string('x', 300) + " *");
                    ModalStack stack = new ModalStack();
                    stack.Push(modal);
                    modal.Render(new BufferSurface(new CellBuffer(30, 20)));
                    modal.Render(new BufferSurface(new CellBuffer(120, 40)));
                    MuxAssert.IsFalse(modal.Completion.IsCompleted, "still waiting");
                    return Task.CompletedTask;
                })
            });
        }
    }
}
