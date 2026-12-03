namespace Mux.Cli.Commands
{
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Globalization;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Machine-readable endpoint metadata with redacted header values.
    /// </summary>
    public class EndpointInspectionRecord
    {
        /// <summary>
        /// Configuration advisories for the endpoint (settings with no effect, or combinations likely to fail).
        /// </summary>
        public List<string> Advisories { get; set; } = new List<string>();

        /// <summary>
        /// Endpoint name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Adapter type.
        /// </summary>
        public string AdapterType { get; set; } = string.Empty;

        /// <summary>
        /// Base URL.
        /// </summary>
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// Model identifier.
        /// </summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>
        /// Whether this is the default endpoint.
        /// </summary>
        public bool IsDefault { get; set; }

        /// <summary>
        /// Maximum output tokens.
        /// </summary>
        public int MaxTokens { get; set; }

        /// <summary>
        /// Sampling temperature.
        /// </summary>
        public double Temperature { get; set; }

        /// <summary>
        /// Context window size.
        /// </summary>
        public int ContextWindow { get; set; }

        /// <summary>
        /// Timeout in milliseconds.
        /// </summary>
        public int TimeoutMs { get; set; }

        /// <summary>
        /// Whether this endpoint auto-approves tool calls.
        /// </summary>
        public bool AutoApproveTools { get; set; }

        /// <summary>Interactive approval countdown; null inherits global, zero disables.</summary>
        public int? ToolAutoApproveSeconds { get; set; }

        /// <summary>
        /// Endpoint-scoped maximum agent iterations, or null to inherit the global setting.
        /// </summary>
        public int? MaxAgentIterations { get; set; }

        /// <summary>
        /// Effective maximum agent iterations after applying the endpoint override, if any.
        /// </summary>
        public int EffectiveMaxAgentIterations { get; set; }

        /// <summary>
        /// Source of the effective maximum agent iterations value: endpoint or settings.
        /// </summary>
        public string MaxAgentIterationsSource { get; set; } = string.Empty;

        /// <summary>
        /// Whether tool calling is enabled.
        /// </summary>
        public bool ToolsEnabled { get; set; }

        /// <summary>
        /// Header names configured for the endpoint.
        /// </summary>
        public List<string> HeaderNames { get; set; } = new List<string>();

        /// <summary>
        /// Header values with secrets redacted.
        /// </summary>
        public Dictionary<string, string> Headers { get; set; } = new Dictionary<string, string>();
    }
}
