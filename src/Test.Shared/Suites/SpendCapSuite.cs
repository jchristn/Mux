namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Suites.Spend;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for spend caps (<c>limits.maxRunUsd</c>, <c>limits.maxDailyUsd</c>): the guard, settings, a cap
    /// hit mid-run, the daily cap across runs through usage.db, unpriced models, and the <c>mux print</c> exit code.
    /// </summary>
    public static class SpendCapSuite
    {
        #region Private-Members

        private const string SuiteId = "SpendCap";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor Create()
        {
            List<TestCaseDescriptor> cases = new List<TestCaseDescriptor>();
            void Add(string id, string name, Func<CancellationToken, Task> body)
            {
                cases.Add(new TestCaseDescriptor(SuiteId, id, name, body));
            }

            void AddSync(string id, string name, Action body)
            {
                cases.Add(new TestCaseDescriptor(SuiteId, id, name, (CancellationToken ct) => { body(); return Task.CompletedTask; }));
            }

            SpendGuardCases.Register(AddSync);
            SpendAgentRunCases.Register(Add, AddSync);

            return new TestSuiteDescriptor(SuiteId, "Spend caps per run and per day", cases);
        }

        #endregion
    }
}
