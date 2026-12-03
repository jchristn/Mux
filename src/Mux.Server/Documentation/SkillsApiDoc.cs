namespace Mux.Server.Documentation
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core.OpenApi;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// OpenAPI route metadata for the operations in the <c>Skills</c> tag. Each field is passed to a route
    /// registration in the matching route registrar.
    /// </summary>
    public static class SkillsApiDoc
    {
        /// <summary>Metadata for <c>GET /v3.0/api/trust</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> TrustGet = m => Sec(Init(m, ApiDocTags.Skills,
            "Read project trust",
            "The trust decision for the project containing `workingDirectory` (the `/trust` command), which gates the project's checked-in skills that run commands.",
            operationId: "getTrust"))
            .WithParameter(Query("workingDirectory", "A directory inside the project. Defaults to the server's current directory.", false, M.String()))
            .WithResponse(200, Ok("ProjectTrustDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/trust</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> TrustPut = m => Sec(Init(m, ApiDocTags.Skills,
            "Set project trust",
            "Records `all`, `playbooks`, or `ignore` for the project containing `WorkingDirectory`; `reset` removes the decision.",
            operationId: "setTrust"))
            .WithRequestBody(Body("ProjectTrustRequest", "The directory and level."))
            .WithResponse(200, Ok("ProjectTrustDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/skills/expand</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Expand = m => Sec(Init(m, ApiDocTags.Skills,
            "Expand a skill invocation",
            "Expands typed slash text (`/<skill> args`) into the user message that runs the skill: the skill body with `$ARGUMENTS` and `$1`..`$9` substituted in prose, plus a `run_skill` hint when the skill has commands. Project skills for `WorkingDirectory` (default: the server's current directory) shadow user skills. Returns `Matched=false` when no usable, user-invocable skill has that name.",
            operationId: "expandSkill"))
            .WithRequestBody(Body("SkillExpandRequestDto", "The typed slash text and an optional working directory."))
            .WithResponse(200, Ok("SkillExpandResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/skills/packs</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPacksList = m => Sec(Init(m, ApiDocTags.Skills,
            "List skill packs",
            "Returns the opt-in skill packs shipped with mux, each with its title, description, category, source, license, skill count, and how many of its skills are installed in the user's skills directory.",
            operationId: "listSkillPacks"))
            .WithResponse(200, OkList("SkillPackDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/skills/packs/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPackGet = m => Sec(Init(m, ApiDocTags.Skills,
            "Get a skill pack",
            "Returns one pack with its skills: id, description, category, file count, and whether each is installed. 404 when no pack has the id.",
            operationId: "getSkillPack"))
            .WithParameter(OpenApiParameterMetadata.Path("id", "The pack id, for example engineering."))
            .WithResponse(200, Ok("SkillPackDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/skills/packs/install</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPackInstall = m => Sec(Init(m, ApiDocTags.Skills,
            "Install a skill pack",
            "Installs every skill in `Pack`, or just `Skill`, into the user's skills directory. Existing folders are skipped: a skill the user created is never replaced, and this pack's own copies are replaced only with `Force`. Returns what was installed and skipped. 400 without a pack, 404 for an unknown pack or skill.",
            operationId: "installSkillPack"))
            .WithRequestBody(Body("SkillPackRequestDto", "The pack (and optionally one skill) to install."))
            .WithResponse(200, Ok("SkillPackResultDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/skills/packs/remove</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPackRemove = m => Sec(Init(m, ApiDocTags.Skills,
            "Remove a skill pack",
            "Removes the skills `Pack` installed (or just `Skill`). Only folders the pack installed are removed; one edited since install is kept unless `Force` is set. Returns what was removed and skipped.",
            operationId: "removeSkillPack"))
            .WithRequestBody(Body("SkillPackRequestDto", "The pack (and optionally one skill) to remove."))
            .WithResponse(200, Ok("SkillPackResultDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/skills</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Sec(Init(m, ApiDocTags.Skills,
            "List skills",
            "Returns the discovered skills with their enabled/valid/mutating state and command counts. The SKILL.md body is omitted here.",
            operationId: "listSkills"))
            .WithResponse(200, OkList("SkillDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/skills/detail</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Detail = m => Sec(Init(m, ApiDocTags.Skills,
            "Read a skill",
            "Returns a single skill including its SKILL.md `Body`, selected by the `name` query parameter.",
            operationId: "getSkill"))
            .WithParameter(Query("name", "The skill name to read.", true))
            .WithResponse(200, Ok("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/skills/enabled</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Enabled = m => Sec(Init(m, ApiDocTags.Skills,
            "Enable or disable a skill",
            "Sets the enabled state of the skill named by `Id`. Returns the refreshed skill list.",
            operationId: "setSkillEnabled"))
            .WithRequestBody(Body("SkillToggleRequest", "The skill id and desired enabled state."))
            .WithResponse(200, OkList("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/skills/category</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Category = m => Sec(Init(m, ApiDocTags.Skills,
            "Set or clear a skill's category",
            "Stores a per-user category override for the skill named by `Id` in skills.json (SKILL.md is never rewritten). The value is normalized to kebab-case (`Code Review` becomes `code-review`); a null or blank `Category` clears the override so the skill uses its SKILL.md category again. Returns the updated skill. 400 for a malformed category, 404 for an unknown skill.",
            operationId: "setSkillCategory"))
            .WithRequestBody(Body("SkillCategoryRequest", "The skill id and its new category, or null to clear."))
            .WithResponse(200, Ok("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/skills/categories</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Categories = m => Sec(Init(m, ApiDocTags.Skills,
            "List skill categories",
            "Returns the categories in use with their skill counts (canonical categories first, in canonical order) and `Known`, the canonical categories a client should offer when editing.",
            operationId: "listSkillCategories"))
            .WithResponse(200, Ok("SkillCategoriesDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/skills</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Create = m => Sec(Init(m, ApiDocTags.Skills,
            "Create a skill",
            "Creates a new skill from a `Name` and a SKILL.md `Body`. Returns the refreshed skill list.",
            operationId: "createSkill"))
            .WithRequestBody(Body("SkillEditRequest", "The new skill's name and SKILL.md body."))
            .WithResponse(200, OkList("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>PUT /v3.0/api/skills/body</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> BodyPut = m => Sec(Init(m, ApiDocTags.Skills,
            "Edit a skill's body",
            "Replaces the SKILL.md `Body` of the skill named by `Id` (or `Name`). Returns the refreshed skill list.",
            operationId: "setSkillBody"))
            .WithRequestBody(Body("SkillEditRequest", "The target skill and its new SKILL.md body."))
            .WithResponse(200, OkList("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>DELETE /v3.0/api/skills</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Skills,
            "Delete a skill",
            "Deletes the skill named by the `name` query parameter. Returns the refreshed skill list.",
            operationId: "deleteSkill"))
            .WithParameter(Query("name", "The skill name to delete.", true))
            .WithResponse(200, OkList("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());
    }
}
