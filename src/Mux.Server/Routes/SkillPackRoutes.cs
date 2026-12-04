namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Skills.Packaging;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes for the opt-in skill packs shipped with mux: list them, show one with its skills' installed state, and
    /// install or remove a pack (or one skill from it) in the user's skills directory. The same operations as
    /// <c>mux skill pack</c> and <c>/packs</c>.
    /// </summary>
    public sealed class SkillPackRoutes
    {
        #region Public-Members

        /// <summary>
        /// Test hook: the pack catalog to serve instead of the bundled one. Null (default) uses the bundled catalog.
        /// </summary>
        public static SkillPackCatalog? CatalogOverride { get; set; }

        /// <summary>
        /// Test hook: the skills directory to install into instead of the configured one. Null (default) uses settings.
        /// </summary>
        public static string? SkillsDirectoryOverride { get; set; }

        #endregion

        #region Private-Members

        private const string Base = "/v3.0/api/skill-packs";

        private readonly ListPager<SkillPackDto> _Pager = new ListPager<SkillPackDto>()
            .Sort("id", p => p.Id).Sort("title", p => p.Title).Sort("category", p => p.Category)
            .Search(p => p.Id).Search(p => p.Title).Search(p => p.Description);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.SkillsApiDoc.SkillPacksList, ListAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}", RouteOperationEnum.Read, Documentation.SkillsApiDoc.SkillPackGet, GetAsync);
            routes.Add(HttpMethod.POST, Base + "/{id}/install", RouteOperationEnum.Write, Documentation.SkillsApiDoc.SkillPackInstall, ctx => ChangeAsync(ctx, true));
            routes.Add(HttpMethod.POST, Base + "/{id}/uninstall", RouteOperationEnum.Write, Documentation.SkillsApiDoc.SkillPackRemove, ctx => ChangeAsync(ctx, false));
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            SkillPackInstaller installer = NewInstaller();
            List<SkillPackDto> packs = new List<SkillPackDto>();
            foreach (SkillPack pack in installer.Catalog.Packs) packs.Add(ToDto(pack, installer, false));
            return Api.OkAsync(ctx, _Pager.Page(ctx, packs));
        }

        private Task GetAsync(HttpContextBase ctx)
        {
            string id = Api.Path(ctx, "id");
            SkillPackInstaller installer = NewInstaller();
            SkillPack? pack = installer.Catalog.Find(id);
            if (pack == null) throw new ResourceNotFoundException("No skill pack has id '" + id + "'.");
            return Api.OkAsync(ctx, ToDto(pack, installer, true));
        }

        private static Task ChangeAsync(HttpContextBase ctx, bool install)
        {
            string id = Api.Path(ctx, "id");
            SkillPackRequestDto body = Api.ReadJson<SkillPackRequestDto>(ctx);
            SkillPackInstaller installer = NewInstaller();
            if (installer.Catalog.Find(id) == null) throw new ResourceNotFoundException("No skill pack has id '" + id + "'.");
            string? skill = String.IsNullOrWhiteSpace(body.Skill) ? null : body.Skill.Trim();
            SkillPackResult result;
            try
            {
                result = install ? installer.Install(id, skill, body.Force) : installer.Remove(id, skill, body.Force);
            }
            catch (KeyNotFoundException ex)
            {
                throw new ResourceNotFoundException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new ConflictException(ErrorCodes.Conflict, ex.Message);
            }

            return Api.OkAsync(ctx, new SkillPackResultDto { Pack = result.Pack, Installed = result.Installed, Removed = result.Removed, Skipped = result.Skipped });
        }

        private static SkillPackInstaller NewInstaller()
        {
            string directory = SkillsDirectoryOverride ?? SettingsLoader.ResolveSkillsDirectory(LoadSettingsSafe());
            return new SkillPackInstaller(directory, CatalogOverride);
        }

        private static SkillPackDto ToDto(SkillPack pack, SkillPackInstaller installer, bool includeSkills)
        {
            SkillPackDto dto = new SkillPackDto
            {
                Id = pack.Id,
                Title = pack.Title,
                Description = pack.Description,
                Category = pack.Category,
                Source = pack.Source,
                License = pack.License,
                SkillCount = pack.Skills.Count,
                InstalledCount = installer.InstalledCount(pack.Id)
            };
            if (includeSkills)
            {
                dto.Skills = new List<SkillPackSkillDto>();
                foreach (BundledSkill skill in pack.Skills)
                {
                    string markdown = skill.SkillMarkdown;
                    dto.Skills.Add(new SkillPackSkillDto
                    {
                        Id = skill.Id,
                        Description = SkillImportNormalizer.ReadFrontmatterValue(markdown, "description") ?? string.Empty,
                        Category = SkillImportNormalizer.ReadFrontmatterValue(markdown, "category") ?? string.Empty,
                        Installed = installer.IsInstalled(pack.Id, skill.Id),
                        FileCount = skill.Files.Count
                    });
                }
            }

            return dto;
        }

        private static MuxSettings LoadSettingsSafe()
        {
            try { return SettingsLoader.LoadSettings(); } catch (Exception) { return new MuxSettings(); }
        }

        #endregion
    }
}
