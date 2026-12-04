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
                ["input"] = Pstr("The typed slash text, for example `/code-review main`."),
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
                ["skills"] = Parr(Ref("SkillPackSkillDto"), "The pack's skills (single-pack route only).")
            }, new Dictionary<string, object?> { ["id"] = "engineering", ["title"] = "Engineering", ["description"] = "Engineering workflow skills.", ["category"] = "engineering", ["source"] = "https://github.com/alirezarezvani/claude-skills", ["license"] = "MIT", ["skillCount"] = 40, ["installedCount"] = 2 });

            s["SkillPackRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["pack"] = Pstr("The pack id (required)."),
                ["skill"] = PstrNullable("One skill to install or remove; omit for the whole pack."),
                ["force"] = Pbool("Reinstall this pack's copies, or remove edited ones.")
            }, new Dictionary<string, object?> { ["pack"] = "engineering", ["skill"] = "tdd-guide", ["force"] = false });

            s["SkillPackResultDto"] = Obj(new Dictionary<string, M>
            {
                ["pack"] = Pstr("The pack id."),
                ["installed"] = Parr(Pstr("A skill id."), "Skill ids installed."),
                ["removed"] = Parr(Pstr("A skill id."), "Skill ids removed."),
                ["skipped"] = Parr(Pstr("id: reason"), "Skills left alone, with the reason.")
            }, new Dictionary<string, object?> { ["pack"] = "engineering", ["installed"] = new[] { "tdd-guide" }, ["removed"] = new object[0], ["skipped"] = new object[0] });

            s["SkillDto"] = Obj(new Dictionary<string, M>
            {
                ["name"] = Pstr("Skill id/name."),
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

            s["SkillCategoryRequest"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("The skill id/name."),
                ["category"] = PstrNullable("The new category (normalized to kebab-case), or null or blank to clear the override.")
            }, new Dictionary<string, object?> { ["id"] = "commit", ["category"] = "workflow" }, new List<string> { "id" }, "Set or clear a skill's category override.");

            s["SkillCategoryCount"] = Obj(new Dictionary<string, M>
            {
                ["category"] = Pstr("The category."),
                ["count"] = Pint("Skills in it."),
                ["known"] = Pbool("Whether it is a canonical category.")
            }, new Dictionary<string, object?> { ["category"] = "review", ["count"] = 5, ["known"] = true });

            s["SkillCategoriesDto"] = Obj(new Dictionary<string, M>
            {
                ["items"] = Parr(Ref("SkillCategoryCount"), "The categories in use."),
                ["count"] = Pint("The number of categories in use."),
                ["known"] = Parr(Pstr("A canonical category."), "The canonical categories, in the order clients should offer them.")
            }, new Dictionary<string, object?> { ["items"] = new object[0], ["count"] = 0, ["known"] = new[] { "git", "review" } });

            s["SkillToggleRequest"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("The skill id/name."),
                ["enabled"] = Pbool("Desired enabled state.")
            }, new Dictionary<string, object?> { ["id"] = "commit", ["enabled"] = true }, new List<string> { "id", "enabled" }, "Enable or disable a skill.");

            s["SkillEditRequest"] = Obj(new Dictionary<string, M>
            {
                ["name"] = Pstr("Skill name (for create, or to target an edit)."),
                ["id"] = Pstr("Skill id (to target an edit)."),
                ["body"] = Pstr("The SKILL.md body.")
            }, new Dictionary<string, object?> { ["name"] = "my-skill", ["id"] = "", ["body"] = "---\nname: my-skill\n---\n\nInstructions…" },
               new List<string> { "body" }, "Create a skill or replace an existing skill's SKILL.md body.");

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
