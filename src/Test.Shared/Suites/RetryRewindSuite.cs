namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Test.Shared.Suites.RetryRewind;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for <c>/retry</c> and the undo that rewinds the conversation: turn starts and cuts, checkpoints
    /// that carry the conversation length, redo after a rewind, <see cref="Mux.Core.Checkpoints.TurnRetryService"/> in
    /// and out of git, the store rewind that bypasses the anti-truncation merge, the <c>session_rewound</c> frame
    /// through the hub and <see cref="Mux.Core.Runs.SessionMirrorClient"/>, the REST endpoint, the terminal commands,
    /// every locale, and every surface's wiring.
    /// </summary>
    public static class RetryRewindSuite
    {
        #region Private-Members

        private const string SuiteId = "RetryRewind";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the retry and rewind suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the retry and rewind cases.</returns>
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

            ConversationRewindCases.Register(AddSync);
            CheckpointRewindCases.Register(Add);
            TurnRetryServiceCases.Register(Add);
            SessionRewindCases.Register(Add);
            RetryEndpointCases.Register(Add);
            TuiRetryCases.Register(Add);
            RetrySurfaceCases.Register(AddSync);

            return new TestSuiteDescriptor(SuiteId, "Retry the last turn and undo with the conversation", cases);
        }

        #endregion
    }
}
