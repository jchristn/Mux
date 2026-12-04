namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Processes;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Routes over the background processes the model started (<c>/v3.0/api/processes</c>): a paged list, one
    /// process, its recent output, stop one, stop all, and clear the exited ones.
    /// <para>Thread safety: register once; handlers are safe to run concurrently.</para>
    /// </summary>
    public sealed class ProcessRoutes
    {
        #region Private-Members

        private const string Base = "/v3.0/api/processes";
        private const int DefaultTailChars = 4000;
        private const int MaxTailChars = 200000;

        private readonly BackgroundProcessRegistry _Registry;
        private readonly ListPager<ProcessDto> _Pager = new ListPager<ProcessDto>()
            .Sort("startedUtc", p => p.StartedUtc).Sort("name", p => p.Name).Sort("id", p => p.Id)
            .Search(p => p.Name).Search(p => p.Command).Timestamp(p => p.StartedUtc);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="registry">The process registry.</param>
        /// <exception cref="ArgumentNullException">registry is null.</exception>
        public ProcessRoutes(BackgroundProcessRegistry registry)
        {
            _Registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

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
            routes.Add(HttpMethod.GET, Base, RouteOperationEnum.Read, Documentation.RunsApiDoc.ProcessesList, ListAsync);
            routes.Add(HttpMethod.DELETE, Base, RouteOperationEnum.Write, Documentation.RunsApiDoc.ProcessesClear, ClearAsync);
            routes.Add(HttpMethod.POST, Base + "/stop-all", RouteOperationEnum.Write, Documentation.RunsApiDoc.ProcessesStopAll, StopAllAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}", RouteOperationEnum.Read, Documentation.RunsApiDoc.ProcessesGet, GetAsync);
            routes.Add(HttpMethod.GET, Base + "/{id}/output", RouteOperationEnum.Read, Documentation.RunsApiDoc.ProcessesOutput, OutputAsync);
            routes.Add(HttpMethod.POST, Base + "/{id}/stop", RouteOperationEnum.Write, Documentation.RunsApiDoc.ProcessesStop, StopAsync);
        }

        #endregion

        #region Private-Methods

        private Task ListAsync(HttpContextBase ctx)
        {
            bool? running = ListQueryParser.Bool(ctx, "running");
            IEnumerable<ProcessDto> items = _Registry.List().Select(ProcessDto.FromInfo);
            if (running.HasValue) items = items.Where(p => p.Running == running.Value);
            return Api.OkAsync(ctx, _Pager.Page(ctx, items));
        }

        private Task GetAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, ProcessDto.FromInfo(Find(Api.Path(ctx, "id"))));
        }

        private Task OutputAsync(HttpContextBase ctx)
        {
            BackgroundProcessInfo info = Find(Api.Path(ctx, "id"));
            int? requested = ListQueryParser.Int(ctx, "chars");
            int chars = requested.HasValue ? Math.Clamp(requested.Value, 1, MaxTailChars) : DefaultTailChars;
            return Api.OkAsync(ctx, new ProcessOutputDto
            {
                Id = info.Id,
                Command = info.Command,
                Text = _Registry.Tail(info.Id, chars) ?? String.Empty,
                Running = info.Running,
                ExitCode = info.ExitCode
            });
        }

        private async Task StopAsync(HttpContextBase ctx)
        {
            BackgroundProcessInfo info = Find(Api.Path(ctx, "id"));
            BackgroundProcessOutput output;
            try
            {
                output = await _Registry.StopAsync(info.Id, ctx.Token).ConfigureAwait(false);
            }
            catch (KeyNotFoundException)
            {
                throw new ResourceNotFoundException("No background process has id '" + info.Id + "'.");
            }

            await Api.OkAsync(ctx, new ProcessOutputDto { Id = output.Id, Command = info.Command, Text = output.Text, Running = output.Running, ExitCode = output.ExitCode }).ConfigureAwait(false);
        }

        private Task StopAllAsync(HttpContextBase ctx)
        {
            return Api.OkAsync(ctx, new ProcessStopAllResponse { StoppedCount = _Registry.StopAll() });
        }

        private Task ClearAsync(HttpContextBase ctx)
        {
            string state = Api.Query(ctx, "state") ?? "exited";
            if (!String.Equals(state, "exited", StringComparison.OrdinalIgnoreCase))
            {
                throw InvalidInputException.ForField("state", "Invalid", "state must be exited: only exited processes can be cleared.");
            }

            return Api.OkAsync(ctx, new DeletedCountResponse { DeletedCount = _Registry.RemoveExited() });
        }

        private BackgroundProcessInfo Find(string id)
        {
            BackgroundProcessInfo? info = _Registry.Get(id);
            if (info == null) throw new ResourceNotFoundException("No background process has id '" + id + "'.");
            return info;
        }

        #endregion
    }
}
