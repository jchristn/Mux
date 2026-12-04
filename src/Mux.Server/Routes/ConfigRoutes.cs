namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Plugins;
    using Mux.Core.Settings;
    using Mux.Core.Subagents;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using TUIKit.Input;
    using WatsonWebserver.Core;

    /// <summary>
    /// Per-record routes for the secret-free config domains: prompt profiles (<c>/prompts</c>), subagents
    /// (<c>/subagents</c>), hooks (<c>/hooks</c>), custom commands (<c>/commands</c>), and keybinding overrides
    /// (<c>/keybindings/{commandId}</c>). Each write is one locked change through the type's mutations service against
    /// the file as it is now, so a client never overwrites records it did not send.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class ConfigRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api";

        private readonly ConfigRecordRoutes<PromptsFile, PromptProfile, PromptProfileDto> _Prompts = new ConfigRecordRoutes<PromptsFile, PromptProfile, PromptProfileDto>(
            Base + "/prompts", "prompt profile",
            origin => new PromptProfileMutations(SettingsLoader.GetConfigDirectory(), origin),
            ToDto, FromDto,
            new ListPager<PromptProfileDto>().Sort("name", p => p.Name).Search(p => p.Name),
            Documentation.PromptsApiDoc.Records);

        private readonly ConfigRecordRoutes<SubagentsFile, SubagentDefinition, SubagentDto> _Subagents = new ConfigRecordRoutes<SubagentsFile, SubagentDefinition, SubagentDto>(
            Base + "/subagents", "subagent",
            origin => new SubagentMutations(SettingsLoader.GetConfigDirectory(), origin),
            ToDto, FromDto,
            new ListPager<SubagentDto>().Sort("name", s => s.Name).Search(s => s.Name).Search(s => s.Description),
            Documentation.SubagentsApiDoc.Records);

        private readonly ConfigRecordRoutes<PluginConfig, HookDefinition, HookDto> _Hooks = new ConfigRecordRoutes<PluginConfig, HookDefinition, HookDto>(
            Base + "/hooks", "hook",
            origin => new HookMutations(SettingsLoader.GetConfigDirectory(), origin),
            ToDto, FromDto,
            new ListPager<HookDto>().Sort("name", h => h.Name).Sort("event", h => h.Event).Search(h => h.Name).Search(h => h.Command),
            Documentation.PluginsApiDoc.HookRecords);

        private readonly ConfigRecordRoutes<PluginConfig, CustomCommandDefinition, CustomCommandDto> _Commands = new ConfigRecordRoutes<PluginConfig, CustomCommandDefinition, CustomCommandDto>(
            Base + "/commands", "custom command",
            origin => new CustomCommandMutations(SettingsLoader.GetConfigDirectory(), origin),
            ToDto, FromDto,
            new ListPager<CustomCommandDto>().Sort("name", c => c.Name).Search(c => c.Name).Search(c => c.Description),
            Documentation.PluginsApiDoc.CommandRecords);

        private readonly ListPager<KeybindingDto> _KeybindingPager = new ListPager<KeybindingDto>().Sort("commandId", k => k.CommandId).Search(k => k.CommandId);
        private readonly ListPager<KeybindingCommandDto> _CommandPager = new ListPager<KeybindingCommandDto>()
            .Sort("commandId", k => k.CommandId).Sort("title", k => k.Title).Sort("category", k => k.Category)
            .Search(k => k.CommandId).Search(k => k.Title);

        #endregion

        #region Public-Methods

        /// <summary>Register routes.</summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            _Prompts.Register(routes);
            routes.Add(HttpMethod.POST, Base + "/prompts/{id}/activate", RouteOperationEnum.Write, Documentation.PromptsApiDoc.Activate, ActivatePromptAsync);
            _Subagents.Register(routes);
            _Hooks.Register(routes);
            _Commands.Register(routes);
            routes.Add(HttpMethod.GET, Base + "/keybindings", RouteOperationEnum.Read, Documentation.KeybindingsApiDoc.Get, ListKeybindingsAsync);
            routes.Add(HttpMethod.GET, Base + "/keybindings/commands", RouteOperationEnum.Read, Documentation.KeybindingsApiDoc.KeybindingCommandsGet, ListKeybindingCommandsAsync);
            routes.Add(HttpMethod.PUT, Base + "/keybindings/{commandId}", RouteOperationEnum.Write, Documentation.KeybindingsApiDoc.Put, SetKeybindingAsync);
            routes.Add(HttpMethod.DELETE, Base + "/keybindings/{commandId}", RouteOperationEnum.Write, Documentation.KeybindingsApiDoc.Delete, ResetKeybindingAsync);
        }

        #endregion

        #region Private-Methods

        private Task ActivatePromptAsync(HttpContextBase ctx)
        {
            PromptProfileMutations mutations = new PromptProfileMutations(SettingsLoader.GetConfigDirectory(), Origin(ctx));
            string idOrName = Api.Path(ctx, "id");
            PromptProfile? prior = mutations.Store.Load().FirstOrDefault(p => String.Equals(p.Id, idOrName, StringComparison.Ordinal))
                ?? mutations.Store.Load().FirstOrDefault(p => String.Equals(p.Name, idOrName, StringComparison.OrdinalIgnoreCase));
            if (prior == null || prior.Id == null) throw new ResourceNotFoundException("No prompt profile has the id or name '" + idOrName + "'.");
            ConfigChangeSet<List<PromptProfile>> changes = mutations.SetActive(prior.Id);
            PromptProfile saved = (changes.Saved ?? new List<PromptProfile>()).First(p => String.Equals(p.Id, prior.Id, StringComparison.Ordinal));
            return Api.OkAsync(ctx, _Prompts.Dto(saved));
        }

        private Task ListKeybindingsAsync(HttpContextBase ctx)
        {
            IEnumerable<KeybindingDto> items = SettingsLoader.LoadKeybindings().Select(kv => new KeybindingDto { CommandId = kv.Key, Chord = kv.Value });
            return Api.OkAsync(ctx, _KeybindingPager.Page(ctx, items));
        }

        // Every bindable command with its default and effective chord, so a client can list commands that have no
        // override, show defaults, unbind, and reset.
        private Task ListKeybindingCommandsAsync(HttpContextBase ctx)
        {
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

            return Api.OkAsync(ctx, _CommandPager.Page(ctx, items));
        }

        // A blank chord unbinds the command (an override to nothing); DELETE resets it to the shipped default.
        private async Task SetKeybindingAsync(HttpContextBase ctx)
        {
            string commandId = Api.Path(ctx, "commandId").Trim();
            KeybindingDto body = Api.ReadJson<KeybindingDto>(ctx);
            string? chord = String.IsNullOrWhiteSpace(body.Chord) ? null : body.Chord.Trim();
            if (chord != null) ValidateChord(chord);
            await new KeybindingMutations(SettingsLoader.GetConfigDirectory(), Origin(ctx)).SetAsync(commandId, chord, ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, new KeybindingDto { CommandId = commandId, Chord = chord }).ConfigureAwait(false);
        }

        // The terminal app skips an override its key parser rejects, so a chord it cannot bind is refused here.
        private static void ValidateChord(string chord)
        {
            try
            {
                KeyChord.Parse(chord);
            }
            catch (ArgumentException e)
            {
                throw InvalidInputException.ForField("chord", "Invalid", "'" + chord + "' is not a key chord: " + e.Message);
            }
            catch (FormatException e)
            {
                throw InvalidInputException.ForField("chord", "Invalid", "'" + chord + "' is not a key chord: " + e.Message);
            }
        }

        private async Task ResetKeybindingAsync(HttpContextBase ctx)
        {
            string commandId = Api.Path(ctx, "commandId").Trim();
            if (!SettingsLoader.LoadKeybindings().TryGetValue(commandId, out string? chord)) throw new ResourceNotFoundException("No keybinding override for '" + commandId + "'.");
            await new KeybindingMutations(SettingsLoader.GetConfigDirectory(), Origin(ctx)).RemoveAsync(commandId, ctx.Token).ConfigureAwait(false);
            await Api.OkAsync(ctx, new KeybindingDto { CommandId = commandId, Chord = chord }).ConfigureAwait(false);
        }

        private static EndpointChangeOriginEnum Origin(HttpContextBase ctx)
        {
            return Api.Context(ctx).IsRelayed ? EndpointChangeOriginEnum.Relay : EndpointChangeOriginEnum.Rest;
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

        // A null prompt field keeps the stored value so a client that omits a field does not clear it.
        private static PromptProfile FromDto(PromptProfileDto dto, PromptProfile? prior)
        {
            return new PromptProfile
            {
                Name = (dto.Name ?? string.Empty).Trim(),
                IsActive = dto.IsActive,
                SystemPrompt = dto.SystemPrompt ?? prior?.SystemPrompt ?? string.Empty,
                ToolsDisabledPrompt = dto.ToolsDisabledPrompt ?? prior?.ToolsDisabledPrompt ?? string.Empty,
                CompactionPrompt = dto.CompactionPrompt ?? prior?.CompactionPrompt ?? string.Empty
            };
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

        private static SubagentDefinition FromDto(SubagentDto dto, SubagentDefinition? prior)
        {
            return new SubagentDefinition
            {
                Name = (dto.Name ?? string.Empty).Trim(),
                Description = dto.Description ?? string.Empty,
                SystemPrompt = dto.SystemPrompt ?? string.Empty,
                EndpointName = String.IsNullOrWhiteSpace(dto.EndpointName) ? null : dto.EndpointName,
                AllowedTools = dto.AllowedTools ?? new List<string>(),
                MaxIterations = dto.MaxIterations,
                Isolation = dto.Isolation
            };
        }

        private static HookDto ToDto(HookDefinition h)
        {
            return new HookDto
            {
                Name = h.Name,
                Event = HookEventEnumConverter.ToWireName(h.Event),
                Matcher = h.Matcher,
                Command = h.Command,
                Args = new List<string>(h.Args),
                Blocking = h.Blocking,
                TimeoutMs = h.TimeoutMs
            };
        }

        private static HookDefinition FromDto(HookDto dto, HookDefinition? prior)
        {
            if (!HookEventEnumConverter.TryParse(dto.Event, out HookEventEnum ev))
            {
                throw InvalidInputException.ForField("event", "Invalid", "Unknown hook event '" + dto.Event + "'.");
            }

            return new HookDefinition
            {
                Name = dto.Name ?? string.Empty,
                Event = ev,
                Matcher = dto.Matcher ?? string.Empty,
                Command = dto.Command ?? string.Empty,
                Args = dto.Args ?? new List<string>(),
                Blocking = dto.Blocking,
                TimeoutMs = dto.TimeoutMs
            };
        }

        private static CustomCommandDto ToDto(CustomCommandDefinition c)
        {
            return new CustomCommandDto
            {
                Name = c.Name,
                Description = c.Description,
                Command = c.Command,
                Args = new List<string>(c.Args),
                TimeoutMs = c.TimeoutMs
            };
        }

        private static CustomCommandDefinition FromDto(CustomCommandDto dto, CustomCommandDefinition? prior)
        {
            return new CustomCommandDefinition
            {
                Name = dto.Name ?? string.Empty,
                Description = dto.Description ?? string.Empty,
                Command = dto.Command ?? string.Empty,
                Args = dto.Args ?? new List<string>(),
                TimeoutMs = dto.TimeoutMs
            };
        }

        #endregion
    }
}
