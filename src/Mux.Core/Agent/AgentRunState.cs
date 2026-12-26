namespace Mux.Core.Agent
{
    using Mux.Core.Llm;

    /// <summary>
    /// The counters and flags of one agent run, shared by the loop and the collaborators that advance them.
    /// <para>Thread safety: not thread-safe; one instance per run, used from the run's loop.</para>
    /// </summary>
    internal sealed class AgentRunState
    {
        /// <summary>The iteration in progress, counted from 1; 0 before the first.</summary>
        internal int IterationCount { get; set; } = 0;

        /// <summary>How many model calls were started.</summary>
        internal int ModelCallCount { get; set; } = 0;

        /// <summary>How many tool calls the model proposed that the loop took up.</summary>
        internal int ToolCallCount { get; set; } = 0;

        /// <summary>How many error events the run raised.</summary>
        internal int ErrorCount { get; set; } = 0;

        /// <summary>How many characters of assistant text were streamed.</summary>
        internal int AssistantTextChars { get; set; } = 0;

        /// <summary>How many times the active conversation was compacted.</summary>
        internal int CompactionCount { get; set; } = 0;

        /// <summary>True when a mutating tool succeeded since the verify command last ran.</summary>
        internal bool FilesChangedSinceVerify { get; set; } = false;

        /// <summary>True when the iteration limit stopped the run.</summary>
        internal bool MaxIterationsReached { get; set; } = false;

        /// <summary>True when the token budget or a spend cap stopped the run.</summary>
        internal bool BudgetExceeded { get; set; } = false;

        /// <summary>True when the run ended on a model or context error.</summary>
        internal bool EndedOnError { get; set; } = false;

        /// <summary>First-token and streaming time across the run's model calls.</summary>
        internal LlmRunTiming ModelTiming { get; } = new LlmRunTiming();
    }
}
