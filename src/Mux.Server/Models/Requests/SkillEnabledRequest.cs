namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>PUT /v3.0/api/skills/{id}/enabled</c>.
    /// </summary>
    public sealed class SkillEnabledRequest
    {
        /// <summary>Whether the skill is enabled. Required.</summary>
        public bool? Enabled { get; set; } = null;
    }
}
