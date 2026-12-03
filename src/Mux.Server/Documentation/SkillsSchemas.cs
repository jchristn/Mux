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
                ["Input"] = Pstr("The typed slash text, for example `/code-review main`."),
                ["WorkingDirectory"] = PstrNullable("The working directory whose project skills apply. Null uses the server's current directory.")
            }, new Dictionary<string, object?> { ["Input"] = "/code-review main", ["WorkingDirectory"] = null });

            s["SkillExpandResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["Matched"] = Pbool("Whether the input named a usable, user-invocable skill."),
                ["Skill"] = Pstr("The matched skill's name."),
                ["Arguments"] = Pstr("The argument text after the skill name."),
                ["Prompt"] = Pstr("The user message to send in place of the slash text."),
                ["IsPlaybook"] = Pbool("Whether the skill declares no commands.")
            }, new Dictionary<string, object?> { ["Matched"] = true, ["Skill"] = "code-review", ["Arguments"] = "main", ["Prompt"] = "Run the \"code-review\" skill with these arguments: main. Its instructions follow.\n\n…", ["IsPlaybook"] = false });

            s["SkillPackSkillDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("The skill id."),
                ["Description"] = Pstr("The skill's description."),
                ["Category"] = Pstr("The skill's category, or empty."),
                ["Installed"] = Pbool("Whether it is installed from this pack."),
                ["FileCount"] = Pint("How many files it bundles, including SKILL.md.")
            }, new Dictionary<string, object?> { ["Id"] = "tdd-guide", ["Description"] = "Drive a change test-first.", ["Category"] = "testing", ["Installed"] = false, ["FileCount"] = 3 });

            s["SkillPackDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("The pack id."),
                ["Title"] = Pstr("A short title."),
                ["Description"] = Pstr("What the pack contains."),
                ["Category"] = Pstr("The category its skills belong to."),
                ["Source"] = Pstr("Where the skills came from."),
                ["License"] = Pstr("The license the skills are distributed under."),
                ["SkillCount"] = Pint("How many skills the pack has."),
                ["InstalledCount"] = Pint("How many of them are installed."),
                ["Skills"] = Parr(Ref("SkillPackSkillDto"), "The pack's skills (single-pack route only).")
            }, new Dictionary<string, object?> { ["Id"] = "engineering", ["Title"] = "Engineering", ["Description"] = "Engineering workflow skills.", ["Category"] = "engineering", ["Source"] = "https://github.com/alirezarezvani/claude-skills", ["License"] = "MIT", ["SkillCount"] = 40, ["InstalledCount"] = 2 });

            s["SkillPackRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["Pack"] = Pstr("The pack id (required)."),
                ["Skill"] = PstrNullable("One skill to install or remove; omit for the whole pack."),
                ["Force"] = Pbool("Reinstall this pack's copies, or remove edited ones.")
            }, new Dictionary<string, object?> { ["Pack"] = "engineering", ["Skill"] = "tdd-guide", ["Force"] = false });

            s["SkillPackResultDto"] = Obj(new Dictionary<string, M>
            {
                ["Pack"] = Pstr("The pack id."),
                ["Installed"] = Parr(Pstr("A skill id."), "Skill ids installed."),
                ["Removed"] = Parr(Pstr("A skill id."), "Skill ids removed."),
                ["Skipped"] = Parr(Pstr("id: reason"), "Skills left alone, with the reason.")
            }, new Dictionary<string, object?> { ["Pack"] = "engineering", ["Installed"] = new[] { "tdd-guide" }, ["Removed"] = new object[0], ["Skipped"] = new object[0] });

            s["SkillDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Skill id/name."),
                ["Title"] = Pstr("Human title."),
                ["Description"] = Pstr("Description."),
                ["Enabled"] = Pbool("Whether the skill is enabled."),
                ["Valid"] = Pbool("Whether the skill validates."),
                ["Mutating"] = Pbool("Whether the skill is mutating."),
                ["Commands"] = Pint("Number of commands."),
                ["Errors"] = Parr(Pstr("A validation error."), "Validation errors, if any."),
                ["Category"] = Pstr("The effective category: the per-user override, then SKILL.md, then inferred, then `general`."),
                ["CategoryOverridden"] = Pbool("Whether Category is a per-user override from skills.json."),
                ["FileCategory"] = Pstr("The category written in SKILL.md, or empty."),
                ["Body"] = PstrNullable("The SKILL.md body (only on the detail route).")
            }, new Dictionary<string, object?>
            {
                ["Name"] = "commit", ["Title"] = "Git commit", ["Description"] = "Craft and make a git commit.",
                ["Enabled"] = true, ["Valid"] = true, ["Mutating"] = true, ["Commands"] = 2, ["Errors"] = new object[0],
                ["Category"] = "git", ["CategoryOverridden"] = false, ["FileCategory"] = "git"
            });

            s["SkillCategoryRequest"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("The skill id/name."),
                ["Category"] = PstrNullable("The new category (normalized to kebab-case), or null or blank to clear the override.")
            }, new Dictionary<string, object?> { ["Id"] = "commit", ["Category"] = "workflow" }, new List<string> { "Id" }, "Set or clear a skill's category override.");

            s["SkillCategoryCount"] = Obj(new Dictionary<string, M>
            {
                ["Category"] = Pstr("The category."),
                ["Count"] = Pint("Skills in it."),
                ["Known"] = Pbool("Whether it is a canonical category.")
            }, new Dictionary<string, object?> { ["Category"] = "review", ["Count"] = 5, ["Known"] = true });

            s["SkillCategoriesDto"] = Obj(new Dictionary<string, M>
            {
                ["Items"] = Parr(Ref("SkillCategoryCount"), "The categories in use."),
                ["Count"] = Pint("The number of categories in use."),
                ["Known"] = Parr(Pstr("A canonical category."), "The canonical categories, in the order clients should offer them.")
            }, new Dictionary<string, object?> { ["Items"] = new object[0], ["Count"] = 0, ["Known"] = new[] { "git", "review" } });

            s["SkillToggleRequest"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("The skill id/name."),
                ["Enabled"] = Pbool("Desired enabled state.")
            }, new Dictionary<string, object?> { ["Id"] = "commit", ["Enabled"] = true }, new List<string> { "Id", "Enabled" }, "Enable or disable a skill.");

            s["SkillEditRequest"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("Skill name (for create, or to target an edit)."),
                ["Id"] = Pstr("Skill id (to target an edit)."),
                ["Body"] = Pstr("The SKILL.md body.")
            }, new Dictionary<string, object?> { ["Name"] = "my-skill", ["Id"] = "", ["Body"] = "---\nname: my-skill\n---\n\nInstructions…" },
               new List<string> { "Body" }, "Create a skill or replace an existing skill's SKILL.md body.");

            s["ProjectTrustDto"] = Obj(new Dictionary<string, M>
            {
                ["WorkingDirectory"] = Pstr("The directory asked about."),
                ["ProjectRoot"] = Pstr("The project root the decision applies to."),
                ["Level"] = Pstr("`all`, `playbooks`, `ignore`, or `unknown`.")
            }, new Dictionary<string, object?> { ["WorkingDirectory"] = "/src/app", ["ProjectRoot"] = "/src/app", ["Level"] = "playbooks" });

            s["ProjectTrustRequest"] = Obj(new Dictionary<string, M>
            {
                ["WorkingDirectory"] = Pstr("A directory inside the project."),
                ["Level"] = Pstr("`all`, `playbooks`, `ignore`, or `reset`.")
            }, new Dictionary<string, object?> { ["WorkingDirectory"] = "/src/app", ["Level"] = "all" }, new List<string> { "WorkingDirectory", "Level" });
        }
    }
}
