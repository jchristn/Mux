namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>PUT /v3.0/api/skills/{id}/category</c>. A null or blank category clears the override so the skill uses
    /// the category in its <c>SKILL.md</c>.
    /// </summary>
    public sealed class SkillCategoryRequestDto
    {
        /// <summary>The category (normalized to kebab-case), or null or blank to clear the override.</summary>
        public string? Category { get; set; } = null;
    }
}
