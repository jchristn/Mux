namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>POST /v3.0/api/skill-packs/{id}/install</c> and <c>/uninstall</c>. Optional: an empty body acts on
    /// the whole pack.
    /// </summary>
    public sealed class SkillPackRequestDto
    {
        /// <summary>One skill of the pack to act on, or null for every skill in it.</summary>
        public string? Skill { get; set; } = null;

        /// <summary>Install: overwrite skills that are already installed. Uninstall: remove skills that were changed
        /// since they were installed. Default false.</summary>
        public bool Force { get; set; } = false;
    }
}
