namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading.Tasks;
    using Mux.Core.Memory;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over persistent memories (<c>/v3.0/api/memories</c>): a paged list, the memory settings for a working
    /// directory, one memory, create, replace, and delete. A memory's id is its slug, unique within its scope; the
    /// project scope is resolved from the <c>workingDirectory</c> query (default: the server's current directory), and
    /// <c>scope</c> picks one scope when a slug exists in both.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class MemoryRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/memories";

        private readonly ListPager<MemoryDto> _Pager = new ListPager<MemoryDto>()
            .Sort("id", m => m.Id).Sort("updatedUtc", m => m.UpdatedUtc).Sort("createdUtc", m => m.CreatedUtc).Sort("scope", m => m.Scope)
            .Search(m => m.Id).Search(m => m.Name).Search(m => m.Description).Search(m => m.Content).Timestamp(m => m.UpdatedUtc);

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
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.MemoryApiDoc.List, ListAsync);
            routes.Add(HttpMethod.POST, Base, RouteOperationEnum.Write, Documentation.MemoryApiDoc.Create, CreateAsync);
            routes.Add(HttpMethod.GET, Base + "/settings", RouteOperationEnum.Read, Documentation.MemoryApiDoc.Settings, SettingsAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}", RouteOperationEnum.Read, Documentation.MemoryApiDoc.Get, GetAsync);
            routes.Add(HttpMethod.PUT, Base + "/{id}", RouteOperationEnum.Write, Documentation.MemoryApiDoc.Put, ReplaceAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{id}", RouteOperationEnum.Write, Documentation.MemoryApiDoc.Delete, DeleteAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            string directory = ResolveDirectory(Api.DecodedQuery(ctx, "workingDirectory"));
            MemoryScopeEnum? scope = Scope(Api.Query(ctx, "scope"));
            MemoryStore store = MemoryStore.FromConfigDirectory();
            List<MemoryEntry> entries = scope.HasValue ? store.List(scope.Value, directory) : store.ListAll(directory);
            return Api.OkAsync(ctx, _Pager.Page(ctx, entries.ConvertAll(ToDto)));
        }

        private Task SettingsAsync(HttpContextBase ctx)
        {
            string directory = ResolveDirectory(Api.DecodedQuery(ctx, "workingDirectory"));
            return Api.OkAsync(ctx, new MemorySettingsDto { WorkingDirectory = directory, ProjectKey = MemoryStore.ProjectKey(directory), Enabled = LoadSettingsSafe().MemoryEnabled });
        }

        private Task GetAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, ToDto(Find(ctx, Api.Path(ctx, "id"))));
        }

        private Task CreateAsync(HttpContextBase ctx)
        {
            MemorySaveRequestDto body = Api.ReadJson<MemorySaveRequestDto>(ctx);
            if (String.IsNullOrWhiteSpace(body.Name)) throw InvalidInputException.Required("name");
            MemoryScopeEnum scope = Scope(body.Scope) ?? MemoryScopeEnum.Project;
            string directory = ResolveDirectory(body.WorkingDirectory);
            MemoryStore store = MemoryStore.FromConfigDirectory();
            if (store.Get(body.Name, scope, directory) != null)
            {
                throw new ConflictException(ErrorCodes.Conflict, "A " + ScopeName(scope) + " memory named '" + MemoryStore.Slugify(body.Name) + "' already exists.") { DetailCode = "Duplicate", Field = "name" };
            }

            MemoryEntry entry = store.Save(body.Name, body.Description, body.Content, scope, directory, out bool _);
            return Api.CreatedAsync(ctx, ToDto(entry));
        }

        private Task ReplaceAsync(HttpContextBase ctx)
        {
            MemoryEntry existing = Find(ctx, Api.Path(ctx, "id"));
            MemoryUpdateRequest body = Api.ReadJson<MemoryUpdateRequest>(ctx);
            string directory = ResolveDirectory(Api.DecodedQuery(ctx, "workingDirectory"));
            string name = String.IsNullOrWhiteSpace(existing.Name) ? existing.Slug : existing.Name;
            MemoryEntry entry = MemoryStore.FromConfigDirectory().Save(name, body.Description, body.Content, existing.Scope, directory, out bool _);
            return Api.OkAsync(ctx, ToDto(entry));
        }

        private Task DeleteAsync(HttpContextBase ctx)
        {
            MemoryEntry existing = Find(ctx, Api.Path(ctx, "id"));
            string directory = ResolveDirectory(Api.DecodedQuery(ctx, "workingDirectory"));
            MemoryEntry? deleted = MemoryStore.FromConfigDirectory().Delete(existing.Slug, existing.Scope, directory);
            if (deleted == null) throw new ResourceNotFoundException("No memory has id '" + existing.Slug + "'.");
            return Api.OkAsync(ctx, ToDto(deleted));
        }

        private static MemoryEntry Find(HttpContextBase ctx, string id)
        {
            string directory = ResolveDirectory(Api.DecodedQuery(ctx, "workingDirectory"));
            MemoryScopeEnum? scope = Scope(Api.Query(ctx, "scope"));
            MemoryEntry? entry = MemoryStore.FromConfigDirectory().Get(id, scope, directory);
            if (entry == null) throw new ResourceNotFoundException("No memory has id '" + id + "'" + (scope.HasValue ? " in the " + ScopeName(scope.Value) + " scope." : "."));
            return entry;
        }

        private static MemoryDto ToDto(MemoryEntry entry)
        {
            return new MemoryDto
            {
                Id = entry.Slug,
                Name = String.IsNullOrWhiteSpace(entry.Name) ? entry.Slug : entry.Name,
                Scope = ScopeName(entry.Scope),
                Description = entry.Description,
                Content = entry.Content,
                CreatedUtc = entry.CreatedUtc,
                UpdatedUtc = entry.UpdatedUtc
            };
        }

        private static string ScopeName(MemoryScopeEnum scope)
        {
            return scope == MemoryScopeEnum.Global ? "global" : "project";
        }

        private static MemoryScopeEnum? Scope(string? value)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            if (!MemoryStore.TryParseScope(value, out MemoryScopeEnum scope)) throw InvalidInputException.ForField("scope", "Invalid", "scope must be project or global.");
            return scope;
        }

        private static string ResolveDirectory(string? requested)
        {
            string directory = String.IsNullOrWhiteSpace(requested) ? Directory.GetCurrentDirectory() : requested;
            if (!Directory.Exists(directory)) throw InvalidInputException.ForField("workingDirectory", "NotFound", "workingDirectory does not exist: " + directory);
            return directory;
        }

        private static MuxSettings LoadSettingsSafe()
        {
            try { return SettingsLoader.LoadSettings(); } catch (Exception) { return new MuxSettings(); }
        }

        #endregion
    }
}
