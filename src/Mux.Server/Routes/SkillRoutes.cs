namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over installed skills (<c>/v3.0/api/skills</c> and <c>/v3.0/api/skill-categories</c>): a paged list, one
    /// skill with its body, create, replace the SKILL.md, enable or disable, set the category, delete, expand a
    /// <c>/skill</c> invocation, and the category counts. A skill's id is its folder name.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class SkillRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/skills";

        private readonly ListPager<SkillDto> _Pager = new ListPager<SkillDto>()
            .Sort("id", s => s.Id).Sort("title", s => s.Title).Sort("category", s => s.Category)
            .Search(s => s.Id).Search(s => s.Title).Search(s => s.Description);

        private readonly ListPager<SkillCategoryCount> _CategoryPager = new ListPager<SkillCategoryCount>()
            .Sort("category", c => c.Category).Sort("count", c => c.Count).Search(c => c.Category);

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
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.SkillsApiDoc.List, ListAsync);
            routes.Add(HttpMethod.POST, Base, RouteOperationEnum.Write, Documentation.SkillsApiDoc.Create, CreateAsync);
            routes.Add(HttpMethod.POST, Base + "/expand", RouteOperationEnum.Read, Documentation.SkillsApiDoc.Expand, SkillExpansion.ExpandAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}", RouteOperationEnum.Read, Documentation.SkillsApiDoc.Detail, GetAsync);
            routes.Add(HttpMethod.PUT, Base + "/{id}", RouteOperationEnum.Write, Documentation.SkillsApiDoc.BodyPut, ReplaceAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{id}", RouteOperationEnum.Write, Documentation.SkillsApiDoc.Delete, DeleteAsync);
            routes.Add(HttpMethod.PUT, Base + "/{id}/enabled", RouteOperationEnum.Write, Documentation.SkillsApiDoc.Enabled, EnabledAsync);
            routes.Add(HttpMethod.PUT, Base + "/{id}/category", RouteOperationEnum.Write, Documentation.SkillsApiDoc.Category, CategoryAsync);
            routes.Add(HttpMethod.GET, "/v3.0/api/skill-categories", RouteOperationEnum.Read, Documentation.SkillsApiDoc.Categories, CategoriesAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            string? category = Api.DecodedQuery(ctx, "category");
            bool? enabled = ListQueryParser.Bool(ctx, "enabled");
            IEnumerable<SkillDto> items = LoadSkills(false);
            if (category != null) items = items.Where(s => String.Equals(s.Category, category, StringComparison.OrdinalIgnoreCase));
            if (enabled.HasValue) items = items.Where(s => s.Enabled == enabled.Value);
            return Api.OkAsync(ctx, _Pager.Page(ctx, items));
        }

        private Task GetAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, Find(Api.Path(ctx, "id"), true));
        }

        private Task CreateAsync(HttpContextBase ctx)
        {
            SkillWriteRequest body = Api.ReadJson<SkillWriteRequest>(ctx);
            if (String.IsNullOrWhiteSpace(body.Name)) throw InvalidInputException.Required("name");
            string name = body.Name.Trim();
            if (!SkillManager.IsValidId(name)) throw InvalidInputException.ForField("name", "Invalid", "A skill name must be a folder id of letters, digits, and dashes.");
            string skillsDir = SkillsDir();
            if (Directory.Exists(Path.Combine(skillsDir, name)))
            {
                throw new ConflictException(ErrorCodes.Conflict, "A skill named '" + name + "' already exists.") { DetailCode = "Duplicate", Field = "name" };
            }

            string dir = new SkillManager(skillsDir).Create(new SkillScaffold { Id = name, Title = name, Description = String.Empty, Mutating = true, Interpreter = "pwsh" });
            if (!String.IsNullOrWhiteSpace(body.Body)) File.WriteAllText(Path.Combine(dir, "SKILL.md"), body.Body);
            return Api.CreatedAsync(ctx, Find(name, true));
        }

        private Task ReplaceAsync(HttpContextBase ctx)
        {
            SkillDto existing = Find(Api.Path(ctx, "id"), false);
            SkillWriteRequest body = Api.ReadJson<SkillWriteRequest>(ctx);
            if (body.Body == null) throw InvalidInputException.Required("body");
            File.WriteAllText(Path.Combine(SkillsDir(), existing.Id, "SKILL.md"), body.Body);
            return Api.OkAsync(ctx, Find(existing.Id, true));
        }

        private Task DeleteAsync(HttpContextBase ctx)
        {
            SkillDto existing = Find(Api.Path(ctx, "id"), true);
            new SkillManager(SkillsDir()).Remove(existing.Id);
            return Api.OkAsync(ctx, existing);
        }

        private Task EnabledAsync(HttpContextBase ctx)
        {
            SkillDto existing = Find(Api.Path(ctx, "id"), false);
            SkillEnabledRequest body = Api.ReadJson<SkillEnabledRequest>(ctx);
            if (!body.Enabled.HasValue) throw InvalidInputException.Required("enabled");
            new SkillManager(SkillsDir()).SetEnabled(existing.Id, body.Enabled.Value);
            return Api.OkAsync(ctx, Find(existing.Id, false));
        }

        private Task CategoryAsync(HttpContextBase ctx)
        {
            SkillDto existing = Find(Api.Path(ctx, "id"), false);
            SkillCategoryRequestDto body = Api.ReadJson<SkillCategoryRequestDto>(ctx);
            if (!SkillCategories.TryParse(body.Category, out string? _, out string error)) throw InvalidInputException.ForField("category", "Invalid", error);
            new SkillManager(SkillsDir()).SetCategory(existing.Id, body.Category);
            return Api.OkAsync(ctx, Find(existing.Id, false));
        }

        private Task CategoriesAsync(HttpContextBase ctx)
        {
            string dir = SkillsDir();
            List<Skill> skills = Directory.Exists(dir) ? new List<Skill>(new SkillLoader(dir).Discover()) : new List<Skill>();
            SkillCategories.ApplyOverrides(skills);
            List<SkillCategoryCount> counts = SkillCategories.Count(skills);
            List<SkillCategoryCount> items = new List<SkillCategoryCount>();
            foreach (string known in SkillCategories.Known)
            {
                SkillCategoryCount? used = counts.FirstOrDefault(c => String.Equals(c.Category, known, StringComparison.OrdinalIgnoreCase));
                items.Add(new SkillCategoryCount { Category = known, Count = used?.Count ?? 0, Known = true });
            }

            items.AddRange(counts.Where(c => !items.Any(i => String.Equals(i.Category, c.Category, StringComparison.OrdinalIgnoreCase))));
            return Api.OkAsync(ctx, _CategoryPager.Page(ctx, items));
        }

        private static SkillDto Find(string id, bool includeBody)
        {
            SkillDto? found = LoadSkills(includeBody).FirstOrDefault(s => String.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
            if (found == null) throw new ResourceNotFoundException("No skill has id '" + id + "'.");
            return found;
        }

        private static string SkillsDir()
        {
            MuxSettings settings;
            try { settings = SettingsLoader.LoadSettings(); } catch (Exception) { settings = new MuxSettings(); }
            return SettingsLoader.ResolveSkillsDirectory(settings);
        }

        private static List<SkillDto> LoadSkills(bool includeBody)
        {
            string dir = SkillsDir();
            if (!Directory.Exists(dir)) return new List<SkillDto>();
            Dictionary<string, bool> enabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (SkillIndexEntry entry in SettingsLoader.LoadSkillIndex())
            {
                if (String.IsNullOrWhiteSpace(entry.Id)) continue;
                enabled[entry.Id] = entry.Enabled;
                if (!String.IsNullOrWhiteSpace(entry.Category)) categories[entry.Id] = entry.Category!;
            }

            List<SkillDto> result = new List<SkillDto>();
            foreach (Skill skill in new SkillLoader(dir).Discover())
            {
                bool isEnabled = enabled.TryGetValue(skill.Manifest.Name, out bool e) ? e : skill.Manifest.Enabled;
                skill.CategoryOverride = categories.TryGetValue(skill.Manifest.Name, out string? overrideCategory) ? overrideCategory : null;
                result.Add(new SkillDto
                {
                    Id = skill.Manifest.Name,
                    Name = skill.Manifest.Name,
                    Title = skill.Manifest.Title,
                    Description = skill.Manifest.Description,
                    Enabled = isEnabled,
                    Valid = skill.IsValid,
                    Mutating = skill.Manifest.Mutating,
                    Commands = skill.Manifest.Commands.Count,
                    Errors = new List<string>(skill.Validation.Errors),
                    Category = skill.Category,
                    CategoryOverridden = skill.CategoryOverride != null,
                    FileCategory = skill.Manifest.Category,
                    Body = includeBody ? skill.Body : null
                });
            }

            return result;
        }

        #endregion
    }
}
