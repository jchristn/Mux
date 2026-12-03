namespace Mux.Cli.Commands
{
    using System.ComponentModel;
    using System.Globalization;

    /// <summary>
    /// Machine-readable endpoint inspection error payload.
    /// </summary>
    public class EndpointInspectionErrorResult
    {
        /// <summary>
        /// Whether the command succeeded.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// Error code.
        /// </summary>
        public string ErrorCode { get; set; } = string.Empty;

        /// <summary>
        /// Human-readable error message.
        /// </summary>
        public string ErrorMessage { get; set; } = string.Empty;

        /// <summary>
        /// Effective config directory.
        /// </summary>
        public string ConfigDirectory { get; set; } = string.Empty;
    }
}
