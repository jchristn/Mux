namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Plugins;
    using Mux.Core.Settings;
    using Mux.Core.Subagents;
    using Mux.Server.Models;
    using WatsonWebserver;

    /// <summary>
    /// GET/PUT collection routes for the secret-free config domains: prompt profiles, subagents, hooks and
    /// custom commands, and keybindings. Each write is one locked change through the type's mutations service
    /// (<see cref="PromptProfileMutations"/>, <see cref="SubagentMutations"/>, <see cref="HookMutations"/> and
    /// <see cref="CustomCommandMutations"/>, <see cref="KeybindingMutations"/>) against the file as it is now.
    /// </summary>
    public sealed class ConfigRoutes
    {
        private static readonly JsonSerializerOptions _JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        private readonly string? _ApiKey;

        /// <summary>Instantiate.</summary>
        /// <param name="apiKey">Configured API key, or null for no-auth.</param>
        public ConfigRoutes(string? apiKey)
        {
            _ApiKey = apiKey;
        }

        /// <summary>Register routes.</summary>
        /// <param name="app">Watson webserver.</param>
        public void Register(Webserver app)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));

            RegisterPrompts(app);
            RegisterSubagents(app);
            RegisterHooks(app);
            RegisterKeybindings(app);
        }

        private object Unauthorized() => new ApiError("Unauthorized", "Authentication required.");

        private T? Parse<T>(string body) where T : class
        {
            try { return JsonSerializer.Deserialize<T>(body ?? string.Empty, _JsonOptions); }
            catch (Exception) { return null; }
        }

        #region Prompts

        private void RegisterPrompts(Webserver app)
        {
            app.Get("/v3.0/api/prompts", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                List<PromptProfileDto> items = SettingsLoader.LoadPrompts().Select(ToDto).ToList();
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(new ListResponse<PromptProfileDto>(items)).ConfigureAwait(false);
            }, Documentation.PromptsApiDoc.Get, true);

            app.Put("/v3.0/api/prompts", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                ListResponse<PromptProfileDto>? payload = Parse<ListResponse<PromptProfileDto>>(req.Http.Request.DataAsString);
                if (payload?.Items == null) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'items' array is required."); }

                if (payload.Items.Any(dto => string.IsNullOrWhiteSpace(dto.Name))) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "Every prompt profile needs a name."); }

                try
                {
                    // One locked change against the file as it is now; each profile keeps its id (matched by name).
                    ConfigChangeSet<List<PromptProfile>> changes = await new PromptProfileMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Rest).ReplaceAllAsync(current =>
                    {
                        Dictionary<string, PromptProfile> existing = current
                            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                        List<PromptProfile> merged = new List<PromptProfile>();
                        foreach (PromptProfileDto dto in payload.Items)
                        {
                            existing.TryGetValue(dto.Name, out PromptProfile? prior);
                            merged.Add(new PromptProfile
                            {
                                Name = dto.Name.Trim(),
                                IsActive = dto.IsActive,
                                SystemPrompt = dto.SystemPrompt ?? string.Empty,
                                // All three prompt fields are now editable; a null field falls back to the prior
                                // stored value so a client that omits a field does not clear it.
                                ToolsDisabledPrompt = dto.ToolsDisabledPrompt ?? prior?.ToolsDisabledPrompt ?? string.Empty,
                                CompactionPrompt = dto.CompactionPrompt ?? prior?.CompactionPrompt ?? string.Empty
                            });
                        }

                        return merged;
                    }, req.Http.Token).ConfigureAwait(false);
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<PromptProfileDto>((changes.Saved ?? new List<PromptProfile>()).Select(ToDto).ToList());
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("SaveFailed", ex.Message); }
            }, Documentation.PromptsApiDoc.Put, true);
        }

        private static PromptProfileDto ToDto(PromptProfile profile)
        {
            return new PromptProfileDto
            {
                Name = profile.Name,
                IsActive = profile.IsActive,
                SystemPrompt = profile.SystemPrompt,
                ToolsDisabledPrompt = profile.ToolsDisabledPrompt,
                CompactionPrompt = profile.CompactionPrompt
            };
        }

        #endregion

        #region Subagents

        private void RegisterSubagents(Webserver app)
        {
            app.Get("/v3.0/api/subagents", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                List<SubagentDto> items = SettingsLoader.LoadSubagents().Select(ToDto).ToList();
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(new ListResponse<SubagentDto>(items)).ConfigureAwait(false);
            }, Documentation.SubagentsApiDoc.Get, true);

            app.Put("/v3.0/api/subagents", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                ListResponse<SubagentDto>? payload = Parse<ListResponse<SubagentDto>>(req.Http.Request.DataAsString);
                if (payload?.Items == null) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'items' array is required."); }

                try
                {
                    List<SubagentDefinition> replacement = payload.Items.Select(dto => new SubagentDefinition
                    {
                        Name = (dto.Name ?? string.Empty).Trim(),
                        Description = dto.Description ?? string.Empty,
                        SystemPrompt = dto.SystemPrompt ?? string.Empty,
                        EndpointName = string.IsNullOrWhiteSpace(dto.EndpointName) ? null : dto.EndpointName,
                        AllowedTools = dto.AllowedTools ?? new List<string>(),
                        MaxIterations = dto.MaxIterations,
                        Isolation = dto.Isolation
                    }).ToList();

                    ConfigChangeSet<List<SubagentDefinition>> changes = await new SubagentMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Rest).ReplaceAllAsync(current => replacement, req.Http.Token).ConfigureAwait(false);
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<SubagentDto>((changes.Saved ?? new List<SubagentDefinition>()).Select(ToDto).ToList());
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("SaveFailed", ex.Message); }
            }, Documentation.SubagentsApiDoc.Put, true);
        }

        private static SubagentDto ToDto(SubagentDefinition s)
        {
            return new SubagentDto
            {
                Name = s.Name,
                Description = s.Description,
                SystemPrompt = s.SystemPrompt,
                EndpointName = s.EndpointName,
                AllowedTools = new List<string>(s.AllowedTools),
                MaxIterations = s.MaxIterations,
                Isolation = s.Isolation
            };
        }

        #endregion

        #region Hooks

        private void RegisterHooks(Webserver app)
        {
            app.Get("/v3.0/api/hooks", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                PluginConfig config = SettingsLoader.LoadPluginConfig();
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(ToDto(config)).ConfigureAwait(false);
            }, Documentation.PluginsApiDoc.HooksGet, true);

            app.Put("/v3.0/api/hooks", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                PluginConfigDto? dto = Parse<PluginConfigDto>(req.Http.Request.DataAsString);
                if (dto == null) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "A plugin config object is required."); }

                try
                {
                    PluginConfig config = new PluginConfig
                    {
                        Hooks = (dto.Hooks ?? new List<HookDto>()).Select(h =>
                        {
                            HookEventEnumConverter.TryParse(h.Event, out HookEventEnum ev);
                            return new HookDefinition
                            {
                                Name = h.Name ?? string.Empty,
                                Event = ev,
                                Matcher = h.Matcher ?? string.Empty,
                                Command = h.Command ?? string.Empty,
                                Args = h.Args ?? new List<string>(),
                                Blocking = h.Blocking,
                                TimeoutMs = h.TimeoutMs
                            };
                        }).ToList(),
                        Commands = (dto.Commands ?? new List<CustomCommandDto>()).Select(c => new CustomCommandDefinition
                        {
                            Name = c.Name ?? string.Empty,
                            Description = c.Description ?? string.Empty,
                            Command = c.Command ?? string.Empty,
                            Args = c.Args ?? new List<string>(),
                            TimeoutMs = c.TimeoutMs
                        }).ToList()
                    };

                    // Each array is one locked change against hooks.json as it is now; records keep their ids by name.
                    string configDirectory = SettingsLoader.GetConfigDirectory();
                    await new HookMutations(configDirectory, EndpointChangeOriginEnum.Rest).ReplaceAllAsync(current => config.Hooks, req.Http.Token).ConfigureAwait(false);
                    await new CustomCommandMutations(configDirectory, EndpointChangeOriginEnum.Rest).ReplaceAllAsync(current => config.Commands, req.Http.Token).ConfigureAwait(false);
                    req.Http.Response.StatusCode = 200;
                    return await Task.FromResult<object>(ToDto(SettingsLoader.LoadPluginConfig())).ConfigureAwait(false);
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("SaveFailed", ex.Message); }
            }, Documentation.PluginsApiDoc.HooksPut, true);
        }

        private static PluginConfigDto ToDto(PluginConfig config)
        {
            return new PluginConfigDto
            {
                Hooks = config.Hooks.Select(h => new HookDto
                {
                    Name = h.Name,
                    Event = HookEventEnumConverter.ToWireName(h.Event),
                    Matcher = h.Matcher,
                    Command = h.Command,
                    Args = new List<string>(h.Args),
                    Blocking = h.Blocking,
                    TimeoutMs = h.TimeoutMs
                }).ToList(),
                Commands = config.Commands.Select(c => new CustomCommandDto
                {
                    Name = c.Name,
                    Description = c.Description,
                    Command = c.Command,
                    Args = new List<string>(c.Args),
                    TimeoutMs = c.TimeoutMs
                }).ToList()
            };
        }

        #endregion

        #region Keybindings

        private void RegisterKeybindings(Webserver app)
        {
            app.Get("/v3.0/api/keybindings", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                List<KeybindingDto> items = SettingsLoader.LoadKeybindings().Select(kv => new KeybindingDto { CommandId = kv.Key, Chord = kv.Value }).ToList();
                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(new ListResponse<KeybindingDto>(items)).ConfigureAwait(false);
            }, Documentation.KeybindingsApiDoc.Get, true);

            // Every bindable command with its default and effective chord, so a client can list commands that have no
            // override, show defaults, unbind, and reset (an override equal to the default is dropped on save).
            app.Get("/v3.0/api/keybindings/commands", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                IReadOnlyDictionary<string, string?> overrides = SettingsLoader.LoadKeybindings();
                List<KeybindingCommandDto> items = new List<KeybindingCommandDto>();
                foreach (Mux.Core.Keybindings.KeybindingCommand command in Mux.Core.Keybindings.KeybindingCatalog.Commands)
                {
                    bool overridden = overrides.TryGetValue(command.Id, out string? chord);
                    items.Add(new KeybindingCommandDto
                    {
                        CommandId = command.Id,
                        Title = command.Title,
                        Category = command.Category,
                        DefaultChord = command.DefaultChord,
                        EffectiveChord = overridden ? chord : command.DefaultChord,
                        Overridden = overridden
                    });
                }

                req.Http.Response.StatusCode = 200;
                return await Task.FromResult<object>(new ListResponse<KeybindingCommandDto>(items)).ConfigureAwait(false);
            }, Documentation.KeybindingsApiDoc.KeybindingCommandsGet, true);

            app.Put("/v3.0/api/keybindings", async (req) =>
            {
                if (!ApiAuth.Authorize(req.Http, _ApiKey)) return Unauthorized();
                ListResponse<KeybindingDto>? payload = Parse<ListResponse<KeybindingDto>>(req.Http.Request.DataAsString);
                if (payload?.Items == null) { req.Http.Response.StatusCode = 400; return (object)new ApiError("BadRequest", "An 'items' array is required."); }

                try
                {
                    Dictionary<string, string?> map = new Dictionary<string, string?>(StringComparer.Ordinal);
                    foreach (KeybindingDto dto in payload.Items)
                    {
                        if (string.IsNullOrWhiteSpace(dto.CommandId)) continue;
                        map[dto.CommandId.Trim()] = string.IsNullOrWhiteSpace(dto.Chord) ? null : dto.Chord.Trim();
                    }

                    ConfigChangeSet<Dictionary<string, string?>> changes = await new KeybindingMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Rest).ReplaceAllAsync(map, req.Http.Token).ConfigureAwait(false);
                    req.Http.Response.StatusCode = 200;
                    return (object)new ListResponse<KeybindingDto>((changes.Saved ?? new Dictionary<string, string?>()).Select(kv => new KeybindingDto { CommandId = kv.Key, Chord = kv.Value }).ToList());
                }
                catch (Exception ex) { req.Http.Response.StatusCode = 500; return (object)new ApiError("SaveFailed", ex.Message); }
            }, Documentation.KeybindingsApiDoc.Put, true);
        }

        #endregion
    }
}
