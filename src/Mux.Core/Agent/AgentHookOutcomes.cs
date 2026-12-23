namespace Mux.Core.Agent
{
    using Mux.Core.Plugins;

    /// <summary>
    /// Shared rules for reading a hook's result during a run: whether it spoke to the model (exit 2), whether it
    /// failed (a warning that never blocks work), and the warning event to emit.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class AgentHookOutcomes
    {
        #region Public-Methods

        /// <summary>
        /// Returns whether a hook asked to block, add feedback, or continue: it started, did not time out, and
        /// exited 2. Start failures and timeouts never count, so a broken hook can never block work.
        /// </summary>
        /// <param name="result">The hook result. Required.</param>
        /// <returns>True when the hook exited 2.</returns>
        public static bool IsFeedback(HookRunResult result)
        {
            return result.Started && !result.TimedOut && result.ExitCode == 2;
        }

        /// <summary>
        /// Returns whether a hook failed: it could not start, timed out, or exited with a code other than 0 or 2.
        /// </summary>
        /// <param name="result">The hook result. Required.</param>
        /// <returns>True when the result should be reported as a warning.</returns>
        public static bool IsWarning(HookRunResult result)
        {
            return !result.Started || result.TimedOut || (result.ExitCode != 0 && result.ExitCode != 2);
        }

        /// <summary>
        /// Builds the warning event for a failed hook.
        /// </summary>
        /// <param name="hookEventName">The hook event wire name, for example <c>stop</c>.</param>
        /// <param name="result">The failed hook result. Required.</param>
        /// <param name="toolName">The tool name, or empty for a stop hook.</param>
        /// <param name="toolCallId">The tool call id, or empty for a stop hook.</param>
        /// <returns>A <see cref="HookEvent"/> with the warning outcome.</returns>
        public static HookEvent Warning(string hookEventName, HookRunResult result, string toolName, string toolCallId)
        {
            string reason = !result.Started
                ? "could not start: " + result.StdErr
                : (result.TimedOut ? "timed out and was stopped" : "exited with code " + result.ExitCode + (string.IsNullOrWhiteSpace(result.StdErr) ? string.Empty : ": " + result.StdErr));
            return new HookEvent
            {
                HookEventName = hookEventName,
                HookName = result.HookName,
                Outcome = HookEvent.OutcomeWarning,
                ExitCode = result.ExitCode,
                ToolName = toolName,
                ToolCallId = toolCallId,
                Message = "Hook '" + result.HookName + "' " + reason + "; continuing."
            };
        }

        /// <summary>
        /// Returns the first of two values that is not blank, trimmed, or the fallback.
        /// </summary>
        /// <param name="first">The preferred value. May be null.</param>
        /// <param name="second">The second choice. May be null.</param>
        /// <param name="fallback">Returned when both are blank.</param>
        /// <returns>The chosen value.</returns>
        public static string FirstNonEmpty(string? first, string? second, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(first)) return first!.Trim();
            if (!string.IsNullOrWhiteSpace(second)) return second!.Trim();
            return fallback;
        }

        #endregion
    }
}
