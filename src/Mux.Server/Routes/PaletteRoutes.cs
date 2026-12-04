namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Theming;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// REST routes for the shared color palettes: a paged list of every built-in and custom palette, one palette, the
    /// active choice, and per-record create, replace, and delete for custom palettes (built-ins are protected). Changes
    /// land in the shared <c>settings.json</c>, so the TUI, desktop app, web dashboard, and VS Code all follow them.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class PaletteRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/palettes";

        private readonly ListPager<PaletteDto> _Pager = new ListPager<PaletteDto>()
            .Sort("id", p => p.Id).Sort("name", p => p.Name).Search(p => p.Id).Search(p => p.Name);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register the palette routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.PalettesApiDoc.Get, ListAsync);
            routes.Add(HttpMethod.POST, Base, RouteOperationEnum.Write, Documentation.PalettesApiDoc.Create, CreateAsync);
            routes.Add(HttpMethod.GET, Base + "/active", RouteOperationEnum.Read, Documentation.PalettesApiDoc.GetActive, GetActiveAsync);
            routes.Add(HttpMethod.PUT, Base + "/active", RouteOperationEnum.Write, Documentation.PalettesApiDoc.SetActive, SetActiveAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}", RouteOperationEnum.Read, Documentation.PalettesApiDoc.GetOne, GetAsync);
            routes.Add(HttpMethod.PUT, Base + "/{id}", RouteOperationEnum.Write, Documentation.PalettesApiDoc.Put, ReplaceAsync);
            routes.Add(HttpMethod.DELETE, Base + "/{id}", RouteOperationEnum.Write, Documentation.PalettesApiDoc.Delete, DeleteAsync);
        }

        /// <summary>
        /// Every built-in and custom palette for the given settings.
        /// </summary>
        /// <param name="settings">The loaded settings.</param>
        /// <returns>The palettes.</returns>
        /// <exception cref="ArgumentNullException">settings is null.</exception>
        public static List<PaletteDto> All(MuxSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            return ColorPaletteCatalog.GetAll(settings.CustomPalettes).Select(PaletteDto.FromPalette).ToList();
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, _Pager.Page(ctx, All(SettingsLoader.LoadSettings())));
        }

        private Task GetAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, Find(Api.Path(ctx, "id")));
        }

        private Task GetActiveAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, Active());
        }

        private Task SetActiveAsync(HttpContextBase ctx)
        {
            PaletteActiveRequest body = Api.ReadJson<PaletteActiveRequest>(ctx);
            if (String.IsNullOrWhiteSpace(body.Id)) throw InvalidInputException.Required("id");
            try
            {
                ColorPaletteSettings.SetActive(body.Id);
            }
            catch (ArgumentException ex)
            {
                throw new ResourceNotFoundException(CleanMessage(ex));
            }

            return Api.OkAsync(ctx, Active());
        }

        private Task CreateAsync(HttpContextBase ctx)
        {
            PaletteDto body = Api.ReadJson<PaletteDto>(ctx);
            if (String.IsNullOrWhiteSpace(body.Id)) throw InvalidInputException.Required("id");
            Protect(body.Id);
            if (All(SettingsLoader.LoadSettings()).Any(p => String.Equals(p.Id, body.Id.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new ConflictException(ErrorCodes.Conflict, "A palette with id '" + body.Id.Trim() + "' already exists.") { DetailCode = "Duplicate", Field = "id" };
            }

            return Api.CreatedAsync(ctx, Save(body));
        }

        private Task ReplaceAsync(HttpContextBase ctx)
        {
            string id = Api.Path(ctx, "id");
            Protect(id);
            Find(id);
            PaletteDto body = Api.ReadJson<PaletteDto>(ctx);
            body.Id = id;
            return Api.OkAsync(ctx, Save(body));
        }

        private Task DeleteAsync(HttpContextBase ctx)
        {
            string id = Api.Path(ctx, "id");
            Protect(id);
            PaletteDto prior = Find(id);
            if (!ColorPaletteSettings.DeleteCustom(id)) throw new ResourceNotFoundException("No custom palette has id '" + id + "'.");
            return Api.OkAsync(ctx, prior);
        }

        private static PaletteDto Save(PaletteDto body)
        {
            try
            {
                return PaletteDto.FromPalette(ColorPaletteSettings.SaveCustom(body.ToPalette(), false));
            }
            catch (ArgumentException ex)
            {
                throw new InvalidInputException(ErrorCodes.ValidationFailed, CleanMessage(ex));
            }
        }

        private static void Protect(string id)
        {
            if (ColorPaletteCatalog.IsReservedId(id))
            {
                throw new ConflictException(ErrorCodes.ProtectedRecord, "Built-in palette '" + id + "' cannot be changed or deleted; save a custom palette with its own id.");
            }
        }

        private static PaletteDto Find(string id)
        {
            PaletteDto? palette = All(SettingsLoader.LoadSettings()).FirstOrDefault(p => String.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            if (palette == null) throw new ResourceNotFoundException("No palette has id '" + id + "'.");
            return palette;
        }

        private static PaletteActiveDto Active()
        {
            MuxSettings settings = SettingsLoader.LoadSettings();
            return new PaletteActiveDto { Active = settings.ColorPalette, DefaultId = ColorPaletteCatalog.DefaultId, CursorBlink = settings.CursorBlink };
        }

        private static string CleanMessage(ArgumentException ex)
        {
            string message = ex.Message;
            int index = message.IndexOf(" (Parameter", StringComparison.Ordinal);
            return index > 0 ? message.Substring(0, index) : message;
        }

        #endregion
    }
}
