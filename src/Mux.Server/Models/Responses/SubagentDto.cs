namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>A subagent definition projected for editing.</summary>
    public sealed class SubagentDto : IRecordDto
    {
        /// <summary>Unique subagent name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The stable record id; null on a create body.</summary>
        public string? Id { get; set; }

        /// <summary>The record's revision for <c>If-Match</c> (read-only).</summary>
        public string? Revision { get; set; }

        /// <summary>Short description surfaced to the model.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>System prompt for the isolated child run.</summary>
        public string SystemPrompt { get; set; } = string.Empty;

        /// <summary>Endpoint override, or null to inherit.</summary>
        public string? EndpointName { get; set; }

        /// <summary>Tool-name globs the child is limited to.</summary>
        public List<string> AllowedTools { get; set; } = new List<string>();

        /// <summary>Iteration cap, or null to inherit.</summary>
        public int? MaxIterations { get; set; }

        /// <summary>Where the subagent works: <c>none</c> (null) or <c>worktree</c>.</summary>
        public string? Isolation { get; set; }
    }
}
