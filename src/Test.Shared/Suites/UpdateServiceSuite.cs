namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Suites.Update;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for signed self-update: minisign keys and signatures (with fixtures from an independent
    /// implementation and the real release key), versions and <c>SHA256SUMS</c>, install detection for every install
    /// method, the opt-outs and the daily check, end-to-end updates from a signed feed on <c>127.0.0.1</c> with every
    /// refusal, the Windows file swap, and <c>mux update</c>.
    /// </summary>
    public static class UpdateServiceSuite
    {
        #region Private-Members

        private const string SuiteId = "UpdateService";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>The descriptor.</returns>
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

            UpdateSignatureCases.Register(AddSync);
            UpdateParsingCases.Register(AddSync);
            UpdateDetectionCases.Register(AddSync);
            UpdateSwapCases.Register(AddSync);
            UpdatePolicyCases.Register(Add, AddSync);
            UpdateInstallCases.Register(Add);
            UpdateCommandCases.Register(Add, AddSync);
            UpdateRouteCases.Register(Add);
            UpdateSurfaceCases.Register(Add, AddSync);
            return new TestSuiteDescriptor(SuiteId, "Signed self-update (mux update)", cases);
        }

        #endregion
    }
}
