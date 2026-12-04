namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>A custom slash command projected for editing.</summary>
    public sealed class CustomCommandDto : IRecordDto
    {
        /// <summary>Slash-command name (no leading slash).</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The stable record id; null on a create body.</summary>
        public string? Id { get; set; }

        /// <summary>The record's revision for <c>If-Match</c> (read-only).</summary>
        public string? Revision { get; set; }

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
