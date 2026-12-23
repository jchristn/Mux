namespace Mux.Core.Models
{
    /// <summary>
    /// The values of <see cref="ConversationMessage.Origin"/>: where a user message came from when mux added it
    /// inside a turn. A user message without an origin is a prompt the person typed and starts a turn.
    /// </summary>
    public static class ConversationMessageOrigins
    {
        #region Public-Members

        /// <summary>A failed verify command handed its output back to the model.</summary>
        public const string Verify = "verify";

        /// <summary>A stop hook asked the model to continue.</summary>
        public const string StopHook = "stop_hook";

        /// <summary>The person sent a message into the running turn.</summary>
        public const string Steering = "steering";

        #endregion
    }
}
