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
            "Records `all`, `playbooks`, or `ignore` for the project containing `workingDirectory`; `reset` removes the decision.",
            operationId: "setTrust"))
            .WithRequestBody(Body("ProjectTrustRequest", "The directory and level."))
            .WithResponse(200, Ok("ProjectTrustDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>POST /v3.0/api/skills/expand</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Expand = m => Sec(Init(m, ApiDocTags.Skills,
            "Expand a skill invocation",
            "Expands typed slash text (`/<skill> args`) into the user message that runs the skill: the skill body with `$ARGUMENTS` and `$1`..`$9` substituted in prose, plus a `run_skill` hint when the skill has commands. Project skills for `workingDirectory` (default: the server's current directory) shadow user skills. Returns `Matched=false` when no usable, user-invocable skill has that name.",
            operationId: "expandSkill"))
            .WithRequestBody(Body("SkillExpandRequestDto", "The typed slash text and an optional working directory."))
            .WithResponse(200, Ok("SkillExpandResponseDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/skill-packs</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPacksList = m => Paged(Sec(Init(m, ApiDocTags.Skills,
            "List skill packs",
            "Returns a page of the bundled skill packs with how many of each pack's skills are installed.",
            operationId: "listSkillPacks")), "id, title, category")
            .WithResponse(200, OkList("SkillPackDto"))
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/skill-packs/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPackGet = m => Sec(Init(m, ApiDocTags.Skills,
            "Read a skill pack",
            "Returns one pack with its skills and whether each is installed.",
            operationId: "getSkillPack"))
            .WithParameter(PathParam("id", "The pack id."))
            .WithResponse(200, Ok("SkillPackDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/skill-packs/{id}/install</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPackInstall = m => Sec(Init(m, ApiDocTags.Skills,
            "Install a skill pack",
            "Installs the pack's skills (or the one named by `skill`) into the skills directory. Skills already installed are skipped unless `force` is true. The body is optional.",
            operationId: "installSkillPack"))
            .WithParameter(PathParam("id", "The pack id."))
            .WithRequestBody(Body("SkillPackRequestDto", "Optional: one skill and the force flag."))
            .WithResponse(200, Ok("SkillPackResultDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/skill-packs/{id}/uninstall</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> SkillPackRemove = m => Sec(Init(m, ApiDocTags.Skills,
            "Uninstall a skill pack",
            "Removes the pack's installed skills (or the one named by `skill`). Skills edited since they were installed stay unless `force` is true. The body is optional.",
            operationId: "uninstallSkillPack"))
            .WithParameter(PathParam("id", "The pack id."))
            .WithRequestBody(Body("SkillPackRequestDto", "Optional: one skill and the force flag."))
            .WithResponse(200, Ok("SkillPackResultDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/skills</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> List = m => Paged(Sec(Init(m, ApiDocTags.Skills,
            "List skills",
            "Returns a page of the installed skills without their bodies. `category` and `enabled` filter; `q` searches the id, title, and description.",
            operationId: "listSkills")), "id, title, category")
            .WithParameter(Query("category", "Only skills in this category.", false))
            .WithParameter(Query("enabled", "`true` or `false`.", false, M.Boolean()))
            .WithResponse(200, OkList("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized());

        /// <summary>Metadata for <c>GET /v3.0/api/skills/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Detail = m => Sec(Init(m, ApiDocTags.Skills,
            "Read a skill",
            "Returns one skill with its SKILL.md body.",
            operationId: "getSkill"))
            .WithParameter(PathParam("id", "The skill id (its folder name)."))
            .WithResponse(200, Ok("SkillDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>POST /v3.0/api/skills</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Create = m => Sec(Init(m, ApiDocTags.Skills,
            "Create a skill",
            "Scaffolds a new skill folder named `name` and, when `body` is given, writes it as the SKILL.md. Returns the created skill.",
            operationId: "createSkill"))
            .WithRequestBody(Body("SkillWriteRequest", "The skill id and optional SKILL.md text."))
            .WithResponse(201, Created("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(409, Conflict());

        /// <summary>Metadata for <c>PUT /v3.0/api/skills/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> BodyPut = m => Sec(Init(m, ApiDocTags.Skills,
            "Replace a skill's SKILL.md",
            "Overwrites the skill's SKILL.md with `body` and returns the skill.",
            operationId: "replaceSkill"))
            .WithParameter(PathParam("id", "The skill id (its folder name)."))
            .WithRequestBody(Body("SkillWriteRequest", "The SKILL.md text (`name` is ignored)."))
            .WithResponse(200, Ok("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/skills/{id}/enabled</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Enabled = m => Sec(Init(m, ApiDocTags.Skills,
            "Enable or disable a skill",
            "Sets whether the skill is offered to the model and returns the skill.",
            operationId: "setSkillEnabled"))
            .WithParameter(PathParam("id", "The skill id (its folder name)."))
            .WithRequestBody(Body("SkillEnabledRequest", "The desired state."))
            .WithResponse(200, Ok("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>PUT /v3.0/api/skills/{id}/category</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Category = m => Sec(Init(m, ApiDocTags.Skills,
            "Set a skill's category",
            "Sets or (with a null or blank `category`) clears the category override; SKILL.md is never rewritten. Returns the skill.",
            operationId: "setSkillCategory"))
            .WithParameter(PathParam("id", "The skill id (its folder name)."))
            .WithRequestBody(Body("SkillCategoryRequestDto", "The category, or null to clear the override."))
            .WithResponse(200, Ok("SkillDto"))
            .WithResponse(400, BadRequest())
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>DELETE /v3.0/api/skills/{id}</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Delete = m => Sec(Init(m, ApiDocTags.Skills,
            "Delete a skill",
            "Deletes the skill's folder and returns the skill as it was.",
            operationId: "deleteSkill"))
            .WithParameter(PathParam("id", "The skill id (its folder name)."))
            .WithResponse(200, Ok("SkillDto"))
            .WithResponse(401, Unauthorized())
            .WithResponse(404, NotFound());

        /// <summary>Metadata for <c>GET /v3.0/api/skill-categories</c>.</summary>
        public static readonly Action<OpenApiRouteMetadata> Categories = m => Paged(Sec(Init(m, ApiDocTags.Skills,
            "List skill categories",
            "Returns a page of the categories in use and the canonical categories (`known`), each with how many skills it holds. Canonical categories come first, in the order clients should offer them.",
            operationId: "listSkillCategories")), "category, count")
            .WithResponse(200, OkList("SkillCategoryCount"))
            .WithResponse(401, Unauthorized());
    }
}
