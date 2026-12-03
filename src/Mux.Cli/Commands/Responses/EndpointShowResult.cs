namespace Mux.Cli.Commands
{
    using System.ComponentModel;
    using System.Globalization;
    using Mux.Core.Settings;

    /// <summary>
    /// Machine-readable endpoint show payload.
    /// </summary>
    public class EndpointShowResult
    {
        /// <summary>
        /// Whether the command succeeded.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// The effective config directory used for the inspection.
        /// </summary>
        public string ConfigDirectory { get; set; } = string.Empty;

        /// <summary>
        /// The inspected endpoint.
        /// </summary>
        public EndpointInspectionRecord Endpoint { get; set; } = new EndpointInspectionRecord();
    }
}
