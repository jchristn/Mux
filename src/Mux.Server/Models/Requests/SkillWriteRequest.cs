namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>POST /v3.0/api/skills</c> (name and optional body) and <c>PUT /v3.0/api/skills/{id}</c> (body; the
    /// name is ignored).
    /// </summary>
    public sealed class SkillWriteRequest
    {
        /// <summary>The skill id, a folder name of letters, digits, and dashes. Required on create.</summary>
        public string? Name { get; set; } = null;

        /// <summary>The full <c>SKILL.md</c> text. On create, null or blank keeps the scaffolded file.</summary>
        public string? Body { get; set; } = null;
    }
}
