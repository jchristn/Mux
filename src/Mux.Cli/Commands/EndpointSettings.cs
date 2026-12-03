namespace Mux.Cli.Commands
{
    using System;
    using System.ComponentModel;

    /// <summary>
    /// Settings for non-interactive endpoint inspection commands.
    /// </summary>
    public class EndpointSettings : CommandSettings
    {
        /// <summary>
        /// The endpoint inspection action to perform.
        /// </summary>
        [Description("Endpoint action: list, ls, or show.")]
        [CommandArgument(0, "<action>")]
        public string Action { get; set; } = string.Empty;

        /// <summary>
        /// Optional endpoint name for the show action.
        /// </summary>
        [Description("Endpoint name for the show action.")]
        [CommandArgument(1, "[name]")]
        public string? Name { get; set; }

        /// <summary>
        /// Output format for the inspection result.
        /// </summary>
        [Description("Output format: text or json.")]
        [CommandOption("--output-format")]
        public string? OutputFormat { get; set; }

        /// <summary>
        /// Override the active config directory used for endpoint inspection.
        /// </summary>
        [Description("Override the active config directory.")]
        [CommandOption("--config-dir")]
        public string? ConfigDir { get; set; }
    }
}
