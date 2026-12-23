namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Suites.Steering;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for steering a running turn: the per-run inbox (order, limits, close, thread safety), delivery
    /// between agent iterations (never inside a tool call), runs against a mock model, the REST route and WebSocket
    /// action with their error codes, persistence in the transcript, the <c>run_steered</c> envelope, the terminal key,
    /// the mirror, translations, and a parity guard over the run builders.
    /// </summary>
    public static class SteeringSuite
    {
        #region Private-Members

        private const string SuiteId = "Steering";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the steering suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the steering cases.</returns>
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

            SteeringInboxCases.Register(AddSync);
            SteeringLoopCases.Register(Add);
            SteeringServerCases.Register(Add, AddSync);
            SteeringSurfaceCases.Register(Add, AddSync);

            return new TestSuiteDescriptor(SuiteId, "Steering a running turn", cases);
        }

        #endregion
    }
}
