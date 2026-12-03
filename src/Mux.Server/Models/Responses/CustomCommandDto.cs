namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>A custom slash command projected for editing.</summary>
    public sealed class CustomCommandDto
    {
        /// <summary>Slash-command name (no leading slash).</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Short description.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Executable to run.</summary>
        public string Command { get; set; } = string.Empty;

        /// <summary>Command arguments.</summary>
        public List<string> Args { get; set; } = new List<string>();

        /// <summary>Per-run timeout in milliseconds.</summary>
        public int TimeoutMs { get; set; } = 30000;
    }
}
