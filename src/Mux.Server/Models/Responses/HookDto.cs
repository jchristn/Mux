namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>An event hook projected for editing.</summary>
    public sealed class HookDto : IRecordDto
    {
        /// <summary>Optional name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The stable record id; null on a create body.</summary>
        public string? Id { get; set; }

        /// <summary>The record's revision for <c>If-Match</c> (read-only).</summary>
        public string? Revision { get; set; }

        /// <summary>Lifecycle event (session-start, user-prompt-submit, session-end, pre-tool-use, post-tool-use, stop).</summary>
        public string Event { get; set; } = "session-start";

        /// <summary>Tool-name glob for pre-tool-use and post-tool-use hooks (alternatives separated by |); empty matches every tool.</summary>
        public string Matcher { get; set; } = string.Empty;

        /// <summary>Executable to run.</summary>
        public string Command { get; set; } = string.Empty;

        /// <summary>Command arguments.</summary>
        public List<string> Args { get; set; } = new List<string>();

        /// <summary>Whether a non-zero exit vetoes a vetoable event.</summary>
        public bool Blocking { get; set; }

        /// <summary>Per-run timeout in milliseconds.</summary>
        public int TimeoutMs { get; set; } = 15000;
    }
}
