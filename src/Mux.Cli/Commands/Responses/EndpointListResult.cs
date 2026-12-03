namespace Mux.Cli.Commands
{
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Globalization;
    using Mux.Core.Settings;

    /// <summary>
    /// Machine-readable endpoint list payload.
    /// </summary>
    public class EndpointListResult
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
        /// The configured endpoints.
        /// </summary>
        public List<EndpointInspectionRecord> Endpoints { get; set; } = new List<EndpointInspectionRecord>();
    }
}
