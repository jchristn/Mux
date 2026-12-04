namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Server.Models;
    using WatsonWebserver;

    /// <summary>
    /// Routes over the user's skills: a list with per-skill enablement, the SKILL.md body for one skill,
    /// enable/disable, and delete. Backed by <see cref="SkillLoader"/> and <see cref="SkillManager"/>.
    /// </summary>
    public sealed class SkillRoutes
    {
        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        private readonly string? _ApiKey;

        /// <summary>Instantiate.</summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        public SkillRoutes(string? apiKey)
        {
            _ApiKey = apiKey;
        }

        /// <summary>Register routes.</summary>
        /// <param name="app">Watson webserver.</param>
        public void Register(Webserver app)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));

            app.Get("/v3.0/api/skills", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                List<SkillDto> items = LoadSkills(includeBody: false);
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(new ListResponse<SkillDto>(items)).ConfigureAwait(false);
            }, Documentation.SkillsApiDoc.List, true);

            app.Get("/v3.0/api/skills/detail", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                string? id = req.Http.Request.Query.Elements["id"];
                if (string.IsNullOrWhiteSpace(id)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'id' query parameter is required."); }

                SkillDto? found = LoadSkills(includeBody: true).FirstOrDefault(s => string.Equals(s.Name, id, StringComparison.OrdinalIgnoreCase));
                if (found == null) { req.Http.Response.StatusCode = 404; return (object)new ApiError("NotFound", "No skill named " + id + "."); }
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(found).ConfigureAwait(false);
            }, Documentation.SkillsApiDoc.Detail, true);

            // Expand "/<skill> args" into the message that runs the skill, as every surface does. Body
            // { "input": "/code-review main", "workingDirectory": "..." }; an unmatched input returns Matched=false.
            app.Post("/v3.0/api/skills/expand", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                SkillExpandRequestDto? dto;
                try { dto = JsonSerializer.Deserialize<SkillExpandRequestDto>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions); }
                catch (Exception) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "Request body is not valid JSON."); }
                if (dto == null || string.IsNullOrWhiteSpace(dto.Input)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'input' is required."); }

                string workingDirectory = string.IsNullOrWhiteSpace(dto.WorkingDirectory) ? Directory.GetCurrentDirectory() : dto.WorkingDirectory!;
                if (!Directory.Exists(workingDirectory)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "workingDirectory does not exist: " + workingDirectory); }

                SkillExpandResponseDto response = new SkillExpandResponseDto();
                MuxSettings settings = LoadSettingsSafe();
                if (settings.SkillsEnabled && SkillInvocationExpander.TryParse(dto.Input, out string name, out string arguments))
                {
                    using (SkillRuntime runtime = SkillRuntime.FromSettings(settings, () => { }))
                    {
                        await runtime.RefreshNowAsync(req.Http.Token).ConfigureAwait(false);
                        if (runtime.TryGetSkill(name, workingDirectory, out Skill skill) && skill.Manifest.UserInvocable)
                        {
                            SkillInvocation invocation = SkillInvocationExpander.Expand(skill, arguments);
                            response.Matched = true;
                            response.Skill = invocation.SkillName;
                            response.Arguments = invocation.Arguments;
                            response.Prompt = invocation.Prompt;
                            response.IsPlaybook = invocation.IsPlaybook;
                        }
                    }
                }

                req.Http.Response.StatusCode = 200;
                return (object)response;
            }, Documentation.SkillsApiDoc.Expand, true);

            // Toggle enablement: body { "id": "...", "enabled": true }.
            app.Put("/v3.0/api/skills/enabled", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                ToggleDto? dto;
                try { dto = JsonSerializer.Deserialize<ToggleDto>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions); }
                catch (Exception) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "Request body is not valid JSON."); }
                if (dto == null || string.IsNullOrWhiteSpace(dto.Id)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'id' is required."); }

                try
                {
                    new SkillManager(SkillsDir()).SetEnabled(dto.Id, dto.Enabled);
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new ListResponse<SkillDto>(LoadSkills(includeBody: false))).ConfigureAwait(false);
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("SaveFailed", ex.Message); }
            }, Documentation.SkillsApiDoc.Enabled, true);

            // Set or clear a skill's category override: body { "id": "...", "category": "review" }; a null or blank
            // category clears it. SKILL.md is never rewritten.
            app.Put("/v3.0/api/skills/category", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                SkillCategoryRequestDto? dto;
                try { dto = JsonSerializer.Deserialize<SkillCategoryRequestDto>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions); }
                catch (Exception) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "Request body is not valid JSON."); }
                if (dto == null || string.IsNullOrWhiteSpace(dto.Id)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'id' is required."); }
                if (!SkillCategories.TryParse(dto.Category, out string? _, out string error)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", error); }

                string dir = SkillsDir();
                if (!SkillManager.IsValidId(dto.Id) || !File.Exists(Path.Combine(dir, dto.Id, "SKILL.md")))
                {
                    req.Http.Response.StatusCode = 404;
                    return (object)new ApiError("NotFound", "No skill named " + dto.Id + ".");
                }

                try
                {
                    new SkillManager(dir).SetCategory(dto.Id, dto.Category);
                    SkillDto? updated = LoadSkills(includeBody: false).FirstOrDefault(s => string.Equals(s.Name, dto.Id, StringComparison.OrdinalIgnoreCase));
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(updated!).ConfigureAwait(false);
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("SaveFailed", ex.Message); }
            }, Documentation.SkillsApiDoc.Category, true);

            app.Get("/v3.0/api/skills/categories", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                string dir = SkillsDir();
                List<Skill> skills = Directory.Exists(dir) ? new List<Skill>(new SkillLoader(dir).Discover()) : new List<Skill>();
                SkillCategories.ApplyOverrides(skills);
                List<SkillCategoryCount> counts = SkillCategories.Count(skills);
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(new SkillCategoriesDto { Items = counts, Count = counts.Count, Known = new List<string>(SkillCategories.Known) }).ConfigureAwait(false);
            }, Documentation.SkillsApiDoc.Categories, true);

            app.Delete("/v3.0/api/skills", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                string? id = req.Http.Request.Query.Elements["id"];
                if (string.IsNullOrWhiteSpace(id)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'id' query parameter is required."); }

                try
                {
                    new SkillManager(SkillsDir()).Remove(id);
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new ListResponse<SkillDto>(LoadSkills(includeBody: false))).ConfigureAwait(false);
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("DeleteFailed", ex.Message); }
            }, Documentation.SkillsApiDoc.Delete, true);

            // Create a new skill: body { "name": "...", "body": "<SKILL.md text>" }.
            app.Post("/v3.0/api/skills", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                SkillEditDto? dto;
                try { dto = JsonSerializer.Deserialize<SkillEditDto>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions); }
                catch (Exception) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "Request body is not valid JSON."); }
                if (dto == null || string.IsNullOrWhiteSpace(dto.Name)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "A 'name' is required."); }
                if (!Mux.Core.Skills.SkillManager.IsValidId(dto.Name)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "Skill name must be a valid folder id (letters, digits, dashes)."); }

                try
                {
                    string skillsDir = SkillsDir();
                    if (Directory.Exists(Path.Combine(skillsDir, dto.Name))) { req.Http.Response.StatusCode = 409; return (object)new ApiError("Conflict", "A skill named '" + dto.Name + "' already exists."); }
                    string dir = new SkillManager(skillsDir).Create(new Mux.Core.Models.SkillScaffold { Id = dto.Name, Title = dto.Name, Description = string.Empty, Mutating = true, Interpreter = "pwsh" });
                    if (!string.IsNullOrWhiteSpace(dto.Body))
                    {
                        File.WriteAllText(Path.Combine(dir, "SKILL.md"), dto.Body);
                    }

                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new ListResponse<SkillDto>(LoadSkills(includeBody: false))).ConfigureAwait(false);
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("CreateFailed", ex.Message); }
            }, Documentation.SkillsApiDoc.Create, true);

            // Overwrite a skill's SKILL.md: body { "id": "...", "body": "..." }.
            app.Put("/v3.0/api/skills/body", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                SkillEditDto? dto;
                try { dto = JsonSerializer.Deserialize<SkillEditDto>(req.Http.Request.DataAsString ?? string.Empty, _JsonOptions); }
                catch (Exception) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "Request body is not valid JSON."); }
                string id = dto?.Id ?? dto?.Name ?? string.Empty;
                if (string.IsNullOrWhiteSpace(id)) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'id' is required."); }

                try
                {
                    string dir = Path.Combine(SkillsDir(), id);
                    if (!Directory.Exists(dir)) { req.Http.Response.StatusCode = 404; return (object)new ApiError("NotFound", "No skill named " + id + "."); }
                    File.WriteAllText(Path.Combine(dir, "SKILL.md"), dto?.Body ?? string.Empty);
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(new ListResponse<SkillDto>(LoadSkills(includeBody: false))).ConfigureAwait(false);
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("SaveFailed", ex.Message); }
            }, Documentation.SkillsApiDoc.BodyPut, true);
        }

        private object Unauthorized() => new ApiError("Unauthorized", "Authentication required.");

        private sealed class SkillEditDto
        {
            public string Name { get; set; } = string.Empty;

            public string Id { get; set; } = string.Empty;

            public string Body { get; set; } = string.Empty;
        }

        private static MuxSettings LoadSettingsSafe()
        {
            try { return SettingsLoader.LoadSettings(); } catch (Exception) { return new MuxSettings(); }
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
                if (!string.IsNullOrWhiteSpace(entry.Id)) enabled[entry.Id] = entry.Enabled;
                if (!string.IsNullOrWhiteSpace(entry.Id) && !string.IsNullOrWhiteSpace(entry.Category)) categories[entry.Id] = entry.Category!;
            }

            List<SkillDto> result = new List<SkillDto>();
            foreach (Skill skill in new SkillLoader(dir).Discover())
            {
                bool isEnabled = enabled.TryGetValue(skill.Manifest.Name, out bool e) ? e : skill.Manifest.Enabled;
                skill.CategoryOverride = categories.TryGetValue(skill.Manifest.Name, out string? overrideCategory) ? overrideCategory : null;
                result.Add(new SkillDto
                {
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

        private sealed class ToggleDto
        {
            public string Id { get; set; } = string.Empty;

            public bool Enabled { get; set; }
        }
    }
}
