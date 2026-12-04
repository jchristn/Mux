namespace Mux.Server.Http
{
    using System;
    using System.Threading.Tasks;
    using Mux.Server.Exceptions;
    using Mux.Server.Security;
    using WatsonWebserver;
    using WatsonWebserver.Core;
    using WatsonWebserver.Core.OpenApi;

    /// <summary>
    /// Registers REST routes in Watson's PreAuthentication (anonymous) or PostAuthentication route tables, static or
    /// parameter by template, with their OpenAPI metadata, and records each in the <see cref="RouteOperationMap"/>. Every
    /// handler is wrapped so a thrown <see cref="MuxApiException"/> (or a known configuration store exception) becomes an
    /// <c>ErrorResponse</c> with the right status, and anything else a logged <c>500</c>.
    /// <para>Thread safety: register routes before the server starts.</para>
    /// </summary>
    public sealed class RouteBuilder
    {
        #region Public-Members

        /// <summary>
        /// The Watson server routes are added to.
        /// </summary>
        public Webserver App { get; }

        /// <summary>
        /// The operation map routes are recorded in.
        /// </summary>
        public RouteOperationMap Operations { get; }

        #endregion

        #region Private-Members

        private readonly Action<string>? _Logger;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="app">The Watson server.</param>
        /// <param name="operations">The operation map to fill.</param>
        /// <param name="logger">Optional log sink for unexpected failures.</param>
        /// <exception cref="ArgumentNullException">app or operations is null.</exception>
        public RouteBuilder(Webserver app, RouteOperationMap operations, Action<string>? logger = null)
        {
            App = app ?? throw new ArgumentNullException(nameof(app));
            Operations = operations ?? throw new ArgumentNullException(nameof(operations));
            _Logger = logger;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register an authenticated (PostAuthentication) route.
        /// </summary>
        /// <param name="method">HTTP method.</param>
        /// <param name="path">Path template; <c>{name}</c> segments make it a parameter route.</param>
        /// <param name="operation">The route's operation class.</param>
        /// <param name="openApi">OpenAPI metadata for the operation.</param>
        /// <param name="handler">The handler; it sends its own response.</param>
        public void Add(HttpMethod method, string path, RouteOperationEnum operation, Action<OpenApiRouteMetadata> openApi, Func<HttpContextBase, Task> handler)
        {
            Register(method, path, true, operation, openApi, handler);
        }

        /// <summary>
        /// Register an anonymous (PreAuthentication) route. Only health and sign-in routes are anonymous.
        /// </summary>
        /// <param name="method">HTTP method.</param>
        /// <param name="path">Path template.</param>
        /// <param name="operation">The route's operation class.</param>
        /// <param name="openApi">OpenAPI metadata for the operation.</param>
        /// <param name="handler">The handler; it sends its own response.</param>
        public void AddAnonymous(HttpMethod method, string path, RouteOperationEnum operation, Action<OpenApiRouteMetadata> openApi, Func<HttpContextBase, Task> handler)
        {
            Register(method, path, false, operation, openApi, handler);
        }

        /// <summary>
        /// Run a handler with the standard failure mapping. Used by <see cref="Add"/> and by the few raw routes (SSE) that
        /// are registered elsewhere.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="logger">Optional log sink for unexpected failures.</param>
        /// <returns>Task.</returns>
        public static async Task RunAsync(HttpContextBase ctx, Func<HttpContextBase, Task> handler, Action<string>? logger)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            try
            {
                await handler(ctx).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ctx.Token.IsCancellationRequested)
            {
                // The client went away.
            }
            catch (Exception e)
            {
                MuxApiException? mapped = ErrorMapper.Translate(e);
                if (mapped != null)
                {
                    await Api.SendErrorAsync(ctx, mapped).ConfigureAwait(false);
                    return;
                }

                string requestId = Api.Context(ctx).RequestId;
                logger?.Invoke("[MuxServer] unhandled " + ctx.Request.Method + " " + ctx.Request.Url.RawWithoutQuery + " request " + requestId + ": " + e);
                await Api.SendErrorAsync(ctx, 500, ErrorCodes.InternalServerError, "An unexpected error occurred: " + e.Message + " Quote request " + requestId + " when reporting it.").ConfigureAwait(false);
            }
        }

        #endregion

        #region Private-Methods

        private void Register(HttpMethod method, string path, bool authenticated, RouteOperationEnum operation, Action<OpenApiRouteMetadata> openApi, Func<HttpContextBase, Task> handler)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentNullException(nameof(path));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            OpenApiRouteMetadata metadata = new OpenApiRouteMetadata();
            openApi?.Invoke(metadata);
            Operations.Add(new RouteDescriptor(method, path, authenticated, operation, metadata.OperationId));
            Action<string>? logger = _Logger;
            Func<HttpContextBase, Task> wrapped = (HttpContextBase ctx) =>
            {
                RequestContext rc = Api.Context(ctx);
                rc.PathTemplate = path;
                rc.Operation = operation;
                return RunAsync(ctx, handler, logger);
            };

            WatsonWebserver.Core.Routing.RoutingGroup group = authenticated ? App.Routes.PostAuthentication : App.Routes.PreAuthentication;
            if (path.Contains('{', StringComparison.Ordinal)) group.Parameter.Add(method, path, wrapped, null, Guid.NewGuid(), null, metadata);
            else group.Static.Add(method, path, wrapped, null, Guid.NewGuid(), null, metadata);
        }

        #endregion
    }
}
