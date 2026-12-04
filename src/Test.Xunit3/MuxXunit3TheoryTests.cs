namespace Test.Xunit3
{
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using global::Test.Shared;
    using Touchstone.Core;
    using Touchstone.Xunit3Adapter;
    using Xunit;

    /// <summary>
    /// Runs each non-skipped MUX Touchstone case as an individual xUnit v3 theory row, giving per-case
    /// visibility in the test explorer. Skipped descriptors are omitted, as they were in the xUnit v2 host, so
    /// the row count matches the NUnit host; the console runner still reports them. Each case executes once
    /// per target framework.
    /// </summary>
    public sealed class MuxXunit3TheoryTests
    {
        /// <summary>
        /// Gets the non-skipped Touchstone cases as xUnit theory data.
        /// </summary>
        /// <returns>Theory data containing one row per non-skipped case.</returns>
        public static TheoryData<TouchstoneXunit3Case> TestCases()
        {
            return TouchstoneXunit3Cases.From<MuxSuiteProvider>(new TestRunOptions { SkipBehavior = SkipBehavior.Omit });
        }

        /// <summary>
        /// Executes a single Touchstone case.
        /// </summary>
        /// <param name="testCase">The row supplied by the theory-data source.</param>
        /// <returns>A task representing the asynchronous test run.</returns>
        [Theory]
        [MemberData(nameof(TestCases))]
        public Task RunTest(TouchstoneXunit3Case testCase)
        {
            global::Test.Shared.Support.LocaleIsolation.ResetForCase();
            return TouchstoneXunit3.ExecuteAsync(testCase, TestContext.Current.CancellationToken);
        }

        /// <summary>
        /// Exposes the MUX suites to the xUnit data source, which rebuilds rows in the process that runs them.
        /// </summary>
        public sealed class MuxSuiteProvider : ITestSuiteProvider
        {
            /// <inheritdoc/>
            public IReadOnlyList<TestSuiteDescriptor> Suites
            {
                get { return MuxSuites.All; }
            }
        }
    }
}
