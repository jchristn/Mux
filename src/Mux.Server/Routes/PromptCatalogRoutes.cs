namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Prompting;
    using Mux.Core.Settings;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over the operational prompt catalog (<c>/v3.0/api/prompt-catalog</c>): every built-in prompt the model
    /// reads, with its default and effective value, and per-key overrides stored in <c>prompts.json</c> (the same
    /// overrides <c>mux prompts</c>, the TUI, and the desktop app edit). A prompt's id is its catalog key.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class PromptCatalogRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/prompt-catalog";

        private readonly ListPager<PromptCatalogEntryDto> _Pager = new ListPager<PromptCatalogEntryDto>()
            .Sort("key", p => p.Key).Sort("kind", p => p.Kind)
            .Search(p => p.Key).Search(p => p.DisplayName).Search(p => p.Description);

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
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.PromptsApiDoc.PromptCatalogGet, ListAsync);
            routes.Add(HttpMethod.GET, Base + "/{key}", RouteOperationEnum.Read, Documentation.PromptsApiDoc.PromptCatalogGetOne, GetAsync);
            routes.Add(HttpMethod.PUT, Base + "/{key}", RouteOperationEnum.Write, Documentation.PromptsApiDoc.PromptCatalogPut, PutAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{key}", RouteOperationEnum.Write, Documentation.PromptsApiDoc.PromptCatalogDelete, DeleteAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            string? kind = Api.Query(ctx, "kind");
            bool? overridden = ListQueryParser.Bool(ctx, "overridden");
            PromptResolver resolver = new PromptResolver(SettingsLoader.LoadOperationalPrompts());
            IEnumerable<PromptCatalogEntryDto> items = PromptCatalog.All.Select(definition => ToDto(definition, resolver));
            if (kind != null) items = items.Where(p => String.Equals(p.Kind, kind, StringComparison.OrdinalIgnoreCase));
            if (overridden.HasValue) items = items.Where(p => p.Overridden == overridden.Value);
            return Api.OkAsync(ctx, _Pager.Page(ctx, items));
        }

        private Task GetAsync(HttpContextBase ctx)
        {
            PromptDefinition definition = Find(Api.Path(ctx, "key"));
            return Api.OkAsync(ctx, ToDto(definition, new PromptResolver(SettingsLoader.LoadOperationalPrompts())));
        }

        private Task PutAsync(HttpContextBase ctx)
        {
            PromptDefinition definition = Editable(Find(Api.Path(ctx, "key")));
            PromptOverrideDto body = Api.ReadJson<PromptOverrideDto>(ctx);
            if (String.IsNullOrWhiteSpace(body.Content))
            {
                throw InvalidInputException.ForField("content", "Required", "'content' is required; send DELETE to restore the default.");
            }

            try
            {
                PromptResolver.SetOverride(definition.Key, body.Content);
            }
            catch (ArgumentException ex)
            {
                throw InvalidInputException.ForField("content", "Invalid", ex.Message);
            }

            return Api.OkAsync(ctx, ToDto(definition, new PromptResolver(SettingsLoader.LoadOperationalPrompts())));
        }

        private Task DeleteAsync(HttpContextBase ctx)
        {
            PromptDefinition definition = Editable(Find(Api.Path(ctx, "key")));
            PromptResolver.ResetToDefault(definition.Key);
            return Api.OkAsync(ctx, ToDto(definition, new PromptResolver(SettingsLoader.LoadOperationalPrompts())));
        }

        private static PromptDefinition Find(string key)
        {
            if (!PromptCatalog.TryGet(key, out PromptDefinition? definition) || definition == null)
            {
                throw new ResourceNotFoundException("No operational prompt has key '" + key + "'.");
            }

            return definition;
        }

        private static PromptDefinition Editable(PromptDefinition definition)
        {
            if (definition.Scope != PromptScope.Global)
            {
                throw InvalidInputException.ForField("key", "NotOverridable", "Prompt '" + definition.Key + "' is " + definition.Scope + "-scoped and has no operational override.");
            }

            return definition;
        }

        private static PromptCatalogEntryDto ToDto(PromptDefinition definition, PromptResolver resolver)
        {
            return new PromptCatalogEntryDto
            {
                Key = definition.Key,
                Kind = definition.Kind.ToWireString(),
                Scope = definition.Scope.ToString(),
                DisplayName = definition.DisplayName,
                Description = definition.Description,
                Placeholders = new List<string>(definition.Placeholders),
                Default = definition.DefaultContent,
                Effective = resolver.GetEffective(definition.Key),
                Overridden = resolver.IsOverridden(definition.Key),
                Editable = definition.Scope == PromptScope.Global
            };
        }

        #endregion
    }
}
