namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using Mux.Core.Models;

    /// <summary>A skill projected for the dashboard (read-mostly).</summary>
    public sealed class SkillDto
    {
        /// <summary>The skill id (its folder name), the path id of <c>/v3.0/api/skills/{id}</c>.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Skill id/name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Human title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Description.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Whether the skill is enabled.</summary>
        public bool Enabled { get; set; }

        /// <summary>Whether the skill validates.</summary>
        public bool Valid { get; set; }

        /// <summary>Whether the skill is mutating.</summary>
        public bool Mutating { get; set; }

        /// <summary>Number of commands.</summary>
        public int Commands { get; set; }

        /// <summary>Validation errors, if any.</summary>
        public List<string> Errors { get; set; } = new List<string>();

        /// <summary>The effective category (override, then SKILL.md, then inferred).</summary>
        public string Category { get; set; } = "general";

        /// <summary>Whether <see cref="Category"/> is a per-user override from skills.json.</summary>
        public bool CategoryOverridden { get; set; }

        /// <summary>The category written in the skill's SKILL.md, or empty.</summary>
        public string FileCategory { get; set; } = string.Empty;

        /// <summary>The SKILL.md body (populated only on the detail route).</summary>
        public string? Body { get; set; }
    }
}
