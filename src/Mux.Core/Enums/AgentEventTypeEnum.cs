namespace Mux.Core.Enums
{
    using System.Runtime.Serialization;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Type of event emitted by the agent loop.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentEventTypeEnum
    {
        /// <summary>
        /// The run has started and effective runtime metadata is available.
        /// </summary>
        [EnumMember(Value = "run_started")]
        RunStarted,

        /// <summary>
        /// Streamed or complete text from the assistant.
        /// </summary>
        [EnumMember(Value = "assistant_text")]
        AssistantText,

        /// <summary>
        /// Streamed reasoning ("thinking") from the assistant, distinct from the final answer text.
        /// </summary>
        [EnumMember(Value = "assistant_thinking")]
        AssistantThinking,

        /// <summary>
        /// A tool call has been proposed by the model.
        /// </summary>
        [EnumMember(Value = "tool_call_proposed")]
        ToolCallProposed,

        /// <summary>
        /// A proposed tool call was approved for execution.
        /// </summary>
        [EnumMember(Value = "tool_call_approved")]
        ToolCallApproved,

        /// <summary>
        /// A tool call has finished executing.
        /// </summary>
        [EnumMember(Value = "tool_call_completed")]
        ToolCallCompleted,

        /// <summary>
        /// An error occurred during agent processing.
        /// </summary>
        [EnumMember(Value = "error")]
        Error,

        /// <summary>
        /// Periodic heartbeat indicating the agent is alive.
        /// </summary>
        [EnumMember(Value = "heartbeat")]
        Heartbeat,

        /// <summary>
        /// Estimated context state for the current conversation.
        /// </summary>
        [EnumMember(Value = "context_status")]
        ContextStatus,

        /// <summary>
        /// A compaction action was applied to reduce context usage.
        /// </summary>
        [EnumMember(Value = "context_compacted")]
        ContextCompacted,

        /// <summary>
        /// The run has finished and a final summary is available.
        /// </summary>
        [EnumMember(Value = "run_completed")]
        RunCompleted,

        /// <summary>
        /// A job's task plan was created, replaced, cleared, or had a task advanced.
        /// </summary>
        [EnumMember(Value = "task_plan_updated")]
        TaskPlanUpdated,

        /// <summary>
        /// A tool or stop hook blocked a call, added feedback, asked the model to continue, or failed (a warning).
        /// </summary>
        [EnumMember(Value = "hook")]
        Hook,

        /// <summary>
        /// The verify command started after a run that changed files.
        /// </summary>
        [EnumMember(Value = "verify_started")]
        VerifyStarted,

        /// <summary>
        /// The verify command finished: passed, handed back to the model, or out of attempts.
        /// </summary>
        [EnumMember(Value = "verify_completed")]
        VerifyCompleted,

        /// <summary>
        /// A message the user sent into the running turn was added to the conversation before the next model call.
        /// </summary>
        [EnumMember(Value = "run_steered")]
        RunSteered,

        /// <summary>
        /// A routing rule chose the endpoint for the run's next model call.
        /// </summary>
        [EnumMember(Value = "route_selected")]
        RouteSelected,

        /// <summary>
        /// The run's and today's spend, after a model call when a spend cap is set or a model is unpriced.
        /// </summary>
        [EnumMember(Value = "spend_status")]
        SpendStatus
    }
}
