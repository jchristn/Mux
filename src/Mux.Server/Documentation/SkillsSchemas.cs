namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Skills</c> operations.
    /// </summary>
    internal static class SkillsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["SkillExpandRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["input"] = PstrNullable("The typed slash text, for example `/code-review main` (required)."),
                ["workingDirectory"] = PstrNullable("The working directory whose project skills apply. Null uses the server's current directory.")
            }, new Dictionary<string, object?> { ["input"] = "/code-review main", ["workingDirectory"] = null });

            s["SkillExpandResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["matched"] = Pbool("Whether the input named a usable, user-invocable skill."),
                ["skill"] = Pstr("The matched skill's name."),
                ["arguments"] = Pstr("The argument text after the skill name."),
                ["prompt"] = Pstr("The user message to send in place of the slash text."),
                ["isPlaybook"] = Pbool("Whether the skill declares no commands.")
            }, new Dictionary<string, object?> { ["matched"] = true, ["skill"] = "code-review", ["arguments"] = "main", ["prompt"] = "Run the \"code-review\" skill with these arguments: main. Its instructions follow.\n\n…", ["isPlaybook"] = false });

            s["SkillPackSkillDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("The skill id."),
                ["description"] = Pstr("The skill's description."),
                ["category"] = Pstr("The skill's category, or empty."),
                ["installed"] = Pbool("Whether it is installed from this pack."),
                ["fileCount"] = Pint("How many files it bundles, including SKILL.md.")
            }, new Dictionary<string, object?> { ["id"] = "tdd-guide", ["description"] = "Drive a change test-first.", ["category"] = "testing", ["installed"] = false, ["fileCount"] = 3 });

            s["SkillPackDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("The pack id."),
                ["title"] = Pstr("A short title."),
                ["description"] = Pstr("What the pack contains."),
                ["category"] = Pstr("The category its skills belong to."),
                ["source"] = Pstr("Where the skills came from."),
                ["license"] = Pstr("The license the skills are distributed under."),
                ["skillCount"] = Pint("How many skills the pack has."),
                ["installedCount"] = Pint("How many of them are installed."),
                ["skills"] = ParrNullable(Ref("SkillPackSkillDto"), "The pack's skills (single-pack route only).")
            }, new Dictionary<string, object?> { ["id"] = "engineering", ["title"] = "Engineering", ["description"] = "Engineering workflow skills.", ["category"] = "engineering", ["source"] = "https://github.com/alirezarezvani/claude-skills", ["license"] = "MIT", ["skillCount"] = 40, ["installedCount"] = 2 });

            s["SkillPackRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["skill"] = PstrNullable("One skill to install or remove; omit for the whole pack."),
                ["force"] = Pbool("Reinstall this pack's copies, or remove edited ones.")
            }, new Dictionary<string, object?> { ["skill"] = "tdd-guide", ["force"] = false });

            s["SkillPackResultDto"] = Obj(new Dictionary<string, M>
            {
                ["pack"] = Pstr("The pack id."),
                ["installed"] = Parr(Pstr("A skill id."), "Skill ids installed."),
                ["removed"] = Parr(Pstr("A skill id."), "Skill ids removed."),
                ["skipped"] = Parr(Pstr("id: reason"), "Skills left alone, with the reason.")
            }, new Dictionary<string, object?> { ["pack"] = "engineering", ["installed"] = new[] { "tdd-guide" }, ["removed"] = new object[0], ["skipped"] = new object[0] });

            s["SkillDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Skill id (its folder name)."),
                ["name"] = Pstr("Skill name, the same as the id."),
                ["title"] = Pstr("Human title."),
                ["description"] = Pstr("Description."),
                ["enabled"] = Pbool("Whether the skill is enabled."),
                ["valid"] = Pbool("Whether the skill validates."),
                ["mutating"] = Pbool("Whether the skill is mutating."),
                ["commands"] = Pint("Number of commands."),
                ["errors"] = Parr(Pstr("A validation error."), "Validation errors, if any."),
                ["category"] = Pstr("The effective category: the per-user override, then SKILL.md, then inferred, then `general`."),
                ["categoryOverridden"] = Pbool("Whether Category is a per-user override from skills.json."),
                ["fileCategory"] = Pstr("The category written in SKILL.md, or empty."),
                ["body"] = PstrNullable("The SKILL.md body (only on the detail route).")
            }, new Dictionary<string, object?>
            {
                ["name"] = "commit", ["title"] = "Git commit", ["description"] = "Craft and make a git commit.",
                ["enabled"] = true, ["valid"] = true, ["mutating"] = true, ["commands"] = 2, ["errors"] = new object[0],
                ["category"] = "git", ["categoryOverridden"] = false, ["fileCategory"] = "git"
            });

            s["SkillCategoryRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["category"] = PstrNullable("The new category (normalized to kebab-case), or null or blank to clear the override.")
            }, new Dictionary<string, object?> { ["category"] = "workflow" }, null, "Set or clear a skill's category override.");

            s["SkillCategoryCount"] = Obj(new Dictionary<string, M>
            {
                ["category"] = Pstr("The category."),
                ["count"] = Pint("Skills in it (0 for a canonical category no skill uses)."),
                ["known"] = Pbool("Whether it is a canonical category.")
            }, new Dictionary<string, object?> { ["category"] = "review", ["count"] = 5, ["known"] = true });

            s["SkillEnabledRequest"] = Obj(new Dictionary<string, M>
            {
                ["enabled"] = PboolNullable("Desired enabled state (required).")
            }, new Dictionary<string, object?> { ["enabled"] = true }, new List<string> { "enabled" }, "Enable or disable a skill.");

            s["SkillWriteRequest"] = Obj(new Dictionary<string, M>
            {
                ["name"] = PstrNullable("Skill id for a create (letters, digits, dashes); ignored on replace."),
                ["body"] = PstrNullable("The SKILL.md text.")
            }, new Dictionary<string, object?> { ["name"] = "my-skill", ["body"] = "---\nname: my-skill\n---\n\nInstructions" }, null, "Create a skill or replace its SKILL.md.");

            s["ProjectTrustDto"] = Obj(new Dictionary<string, M>
            {
                ["workingDirectory"] = Pstr("The directory asked about."),
                ["projectRoot"] = Pstr("The project root the decision applies to."),
                ["level"] = Pstr("`all`, `playbooks`, `ignore`, or `unknown`.")
            }, new Dictionary<string, object?> { ["workingDirectory"] = "/src/app", ["projectRoot"] = "/src/app", ["level"] = "playbooks" });

            s["ProjectTrustRequest"] = Obj(new Dictionary<string, M>
            {
                ["workingDirectory"] = Pstr("A directory inside the project."),
                ["level"] = Pstr("`all`, `playbooks`, `ignore`, or `reset`.")
            }, new Dictionary<string, object?> { ["workingDirectory"] = "/src/app", ["level"] = "all" }, new List<string> { "workingDirectory", "level" });
        }
    }
}
