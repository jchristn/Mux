namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.Commands;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Verify;
    using Test.Shared.Suites.Verify;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the verify command: <see cref="VerifySettings"/> defaults, clamping, JSON, and persistence;
    /// the <see cref="ShellCommandRunner"/> (exit codes, stderr, timeouts, cancellation, output trimming, start failures);
    /// <see cref="VerifyStep"/> decisions (pass, hand-back, limit, report-only); end-to-end agent runs against a mock
    /// model; the JSONL envelope; the print flags; and a parity guard that every surface passes the setting.
    /// </summary>
    public static class VerifySuite
    {
        #region Private-Members

        private const string SuiteId = "Verify";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the verify suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the verify cases.</returns>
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

            VerifySettingsCases.Register(AddSync);
            ShellCommandRunnerCases.Register(Add);
            VerifyStepCases.Register(Add, AddSync);
            VerifyAgentRunCases.Register(Add);
            VerifySurfaceCases.Register(AddSync);
            VerifyTerminalCases.Register(Add, AddSync);
            VerifyProjectCases.Register(Add, AddSync);

            return new TestSuiteDescriptor(SuiteId, "Verify command after a run that changed files", cases);
        }

        #endregion
    }
}
