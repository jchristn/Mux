namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Suites.Routing;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for model routing: the router (rule order and every condition), routing.json and profile
    /// selection, end-to-end runs that move calls between endpoints (subagents, a mid-run switch, compaction, titles,
    /// summaries), event serialization, the usage database, the REST routes, the terminal command, and a parity guard
    /// over every run builder.
    /// </summary>
    public static class EndpointRoutingSuite
    {
        #region Private-Members

        private const string SuiteId = "EndpointRouting";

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

            RoutingRouterCases.Register(AddSync);
            RoutingConfigCases.Register(AddSync);
            RoutingAgentRunCases.Register(Add);
            RoutingSurfaceCases.Register(Add, AddSync);
            RoutingTerminalCases.Register(AddSync);
            RoutingEditorCases.Register(Add, AddSync);

            return new TestSuiteDescriptor(SuiteId, "Model routing rules and profiles", cases);
        }

        #endregion
    }
}
