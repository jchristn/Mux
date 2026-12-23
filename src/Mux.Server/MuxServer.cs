namespace Mux.Server
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server.Administration;
    using Mux.Server.Dashboard;
    using Mux.Server.Models;
    using Mux.Server.Routes;
    using Mux.Server.Runs;
    using Mux.Server.Security;
    using WatsonWebserver;
    using WatsonWebserver.Core;

    /// <summary>
    /// Hosts mux's optional local REST + WebSocket API on Watson 7. The server is opt-in and binds to
    /// loopback by default. Routes call mux's existing in-process services directly; there is no database
    /// layer. Follows the Watson 7 hosting rules in <c>agents/requirements/BACKEND_ARCHITECTURE.md</c>
    /// (registrar classes, Preflight/PostRouting, OpenAPI, 127.0.0.1), with the single-user deviations
    /// documented in <c>docs/REST_API.md</c>.
    /// </summary>
    public sealed class MuxServer : IDisposable
    {
        #region Private-Members

        private const string _Header = "[MuxServer] ";

        private readonly RestServerSettings _Settings;
        private readonly string _Version;
        private readonly SessionStore _SessionStore;
        private readonly Func<List<EndpointConfig>> _EndpointsProvider;
        private readonly Action<string>? _Logger;
        private readonly Mux.Core.Telemetry.UsageQueryService? _UsageQuery;
        private readonly Mux.Core.Telemetry.IUsageRecorder? _UsageRecorder;
        private readonly DateTime _StartUtc = DateTime.UtcNow;
        private readonly CancellationTokenSource _TokenSource = new CancellationTokenSource();

        private Webserver? _App;
        private bool _Disposed = false;
        private System.Threading.Timer? _SummaryCacheTimer;
        private readonly bool _AllowInteractiveTools;
        private readonly Mux.Core.Cloud.CloudRoutePolicy _CloudPolicy;
        private readonly CheckpointRegistry _Checkpoints = new CheckpointRegistry();
        private readonly Mux.Core.Processes.BackgroundProcessRegistry _Processes = CreateProcessRegistry();
        private readonly RunRegistry _Runs;
        private readonly bool _OwnsRuns;
        private SessionStoreWatcher? _StoreWatcher;
        private readonly ConfigEventBroadcaster _ConfigEvents = new ConfigEventBroadcaster();
        private Mux.Core.Settings.ConfigChangeSubscription? _ConfigWatch;
        private EventHandler<Mux.Core.Pricing.PricingRefreshedEventArgs>? _PricingRefreshed;
        private readonly LocalServerSecurity _Security;
        private readonly Http.RouteOperationMap _Operations = new Http.RouteOperationMap();
        private readonly ServerAdministration _Admin;

        #endregion

        #region Public-Members

        /// <summary>
        /// The run registry this server exposes over <c>/v3.0/ws</c> and <c>/v3.0/api/runs</c>.
        /// </summary>
        public RunRegistry Runs => _Runs;

        /// <summary>
        /// The background processes the model starts with <c>process_start</c>, exposed over <c>/v3.0/api/processes</c>.
        /// </summary>
        public Mux.Core.Processes.BackgroundProcessRegistry Processes => _Processes;

        /// <summary>
        /// The Mux Cloud remote-approval policy chat runs and approval routes consult. A
        /// <see cref="Cloud.CloudTunnelHost"/> updates it as the tunnel connects and settings change.
        /// </summary>
        public Mux.Core.Cloud.CloudRoutePolicy CloudPolicy => _CloudPolicy;

        /// <summary>
        /// The Mux Cloud tunnel host attached to this server, or null. <c>GET /v3.0/api/cloud/status</c> reports its
        /// status; without one the route reports status derived from settings.
        /// </summary>
        public Cloud.CloudTunnelHost? CloudHost { get; set; }

        /// <summary>
        /// The request gate and the dashboard sign-in stores (bootstrap codes, sessions, WebSocket tickets). Hosts call
        /// <see cref="LocalServerSecurity.IssueBootstrapCode"/> to open the dashboard signed in.
        /// </summary>
        public LocalServerSecurity Security => _Security;

        /// <summary>
        /// Every REST route this server registered, with its operation class (AUTH-10). Filled by <see cref="Start"/>.
        /// </summary>
        public Http.RouteOperationMap Operations => _Operations;

        /// <summary>
        /// Request history, the audit log, settings administration state, and the restart request (subscribe to
        /// <see cref="ServerAdministration.RestartRequested"/> to honor <c>POST /v3.0/api/restart</c>).
        /// </summary>
        public ServerAdministration Admin => _Admin;

        /// <summary>
        /// The REST settings the server was started with (port, key, SSL). The key is always set: when the settings
        /// carry none, the constructor generates an ephemeral one for this process.
        /// </summary>
        public RestServerSettings Settings => _Settings;

        /// <summary>
        /// Loopback URL other local components (the Mux Cloud forwarder) use to reach this server, always
        /// <c>127.0.0.1</c> regardless of the bind host.
        /// </summary>
        public string LoopbackUrl => (_Settings.Ssl ? "https" : "http") + "://127.0.0.1:" + _Settings.Port;

        /// <summary>
        /// The resolved base URL the server listens on.
        /// </summary>
        public string BaseUrl
        {
            get
            {
                string scheme = _Settings.Ssl ? "https" : "http";
                return scheme + "://" + _Settings.Hostname + ":" + _Settings.Port;
            }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate the server host.
        /// </summary>
        /// <param name="settings">REST server settings. A blank <see cref="RestServerSettings.ApiKey"/> is replaced with
        /// a generated key that lives only as long as this process: the server never runs without authentication.</param>
        /// <param name="version">Product version reported by the health route.</param>
        /// <param name="sessionStore">Session store to read persisted sessions from.</param>
        /// <param name="endpointsProvider">Callback returning the configured endpoints.</param>
        /// <param name="logger">Optional log sink for Watson events.</param>
        /// <param name="usageQuery">Optional usage-telemetry query service backing the dashboard's usage
        /// pages. Null disables the query endpoints (they return empty results with an enabled=false signal).</param>
        /// <param name="usageRecorder">Optional usage recorder so the server's own chat calls are captured.
        /// Null skips recording server-side calls.</param>
        /// <param name="allowInteractiveTools">When true, mutating tools proposed during a dashboard chat
        /// prompt the browser for approval instead of being auto-denied. Defaults to false.</param>
        /// <param name="runs">An externally-owned run registry to share (so a host process such as the desktop
        /// app can register its in-process runs and have them mirrored over this server's WebSocket bridge).
        /// When null, the server creates and owns its own registry. An injected registry is not disposed by
        /// the server.</param>
        public MuxServer(
            RestServerSettings settings,
            string version,
            SessionStore sessionStore,
            Func<List<EndpointConfig>> endpointsProvider,
            Action<string>? logger = null,
            Mux.Core.Telemetry.UsageQueryService? usageQuery = null,
            Mux.Core.Telemetry.IUsageRecorder? usageRecorder = null,
            bool allowInteractiveTools = false,
            RunRegistry? runs = null)
        {
            _Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (String.IsNullOrEmpty(_Settings.ApiKey)) _Settings.ApiKey = Mux.Core.Security.ApiKeyGenerator.GenerateKey();
            _Version = version ?? string.Empty;
            _SessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
            _EndpointsProvider = endpointsProvider ?? throw new ArgumentNullException(nameof(endpointsProvider));
            _Logger = logger;
            _UsageQuery = usageQuery;
            _UsageRecorder = usageRecorder;
            _AllowInteractiveTools = allowInteractiveTools;
            _CloudPolicy = new Mux.Core.Cloud.CloudRoutePolicy(allowInteractiveTools);
            _Runs = runs ?? new RunRegistry();
            _OwnsRuns = runs == null;
            _Security = new LocalServerSecurity(_Settings, logger);
            _Admin = new ServerAdministration(_Settings, logger);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Start the server. Binds the listener and returns.
        /// </summary>
        public void Start()
        {
            WebserverSettings wsSettings = new WebserverSettings();
            wsSettings.Hostname = _Settings.Hostname;
            wsSettings.Port = _Settings.Port;
            wsSettings.Ssl.Enable = _Settings.Ssl;
            wsSettings.WebSockets.Enable = true;

            // Watson adds permissive CORS headers (Access-Control-Allow-Origin: *) to every response by default. CORS is
            // closed here: LocalServerSecurity adds CORS headers only for origins listed in rest.allowedOrigins.
            foreach (string header in new string[] { "Access-Control-Allow-Origin", "Access-Control-Allow-Methods", "Access-Control-Allow-Headers", "Access-Control-Expose-Headers" })
            {
                wsSettings.Headers.DefaultHeaders.Remove(header);
            }

            // Watson's built-in telemetry (the "Watson" meter and activity source): HTTP server metrics and one
            // server span per request, adopting an inbound W3C traceparent. These are Watson's defaults; they are
            // set explicitly so the contract is visible here. A host collects them by subscribing to "Watson"
            // alongside "Mux" (see TELEMETRY.md). Mux's own spans nest under the request span.
            wsSettings.Telemetry.Enable = true;
            wsSettings.Telemetry.EnableMetrics = true;
            wsSettings.Telemetry.EnableTraces = true;
            wsSettings.Telemetry.PropagateContext = true;

            _App = new Webserver(wsSettings, DefaultRouteAsync);
            if (_Logger != null) _App.Events.Logger = _Logger;

            _Admin.Open(Mux.Core.Settings.SettingsLoader.GetConfigDirectory());
            ConfigureServer(_App);
            RegisterRoutes(_App);
            WebSocketBridge bridge = new WebSocketBridge(_Runs, _Version, _CloudPolicy, _ConfigEvents, _Admin);
            // PostAuthentication, so the AuthenticateRequest hook resolves the ticket or bearer first; it never answers a
            // WebSocket upgrade itself, and the bridge closes an unauthenticated socket with an error frame.
            _App.WebSocket("/v3.0/ws", bridge.HandleAsync, true);

            _App.Start(_TokenSource.Token);

            // Watch the shared session store so a turn written directly to disk by ANY process — an in-process
            // terminal or desktop run, or a second server — is rebroadcast to this server's WebSocket clients
            // (the dashboard and the VS Code extension). Without this, a thin client only learns of turns this
            // particular server persisted; with it, every store change reaches every connected surface,
            // independent of which hub or run produced it.
            SessionStoreWatcher watcher = new SessionStoreWatcher(_SessionStore.RootDirectory);
            watcher.Changed += id =>
            {
                _Runs.NotifyTranscriptChanged(id);
                _Runs.NotifySessionsChanged(id);
            };
            watcher.Removed += id => _Runs.NotifySessionsChanged(id);
            watcher.Start();
            _StoreWatcher = watcher;

            // Watch the active configuration directory the same way, so a change to endpoints.json or another
            // configuration file by any writer (a REST call, another surface, a hand edit) reaches every client
            // subscribed with all: true as endpoints_changed or config_changed.
            Mux.Core.Settings.ConfigChangeSubscription configWatch = new Mux.Core.Settings.ConfigChangeSubscription();
            configWatch.EndpointsChanged += (sender, args) => _ConfigEvents.PublishEndpointsChanged(args);
            configWatch.ConfigChanged += (sender, args) => _ConfigEvents.PublishConfigChanged(args);
            _ConfigWatch = configWatch;

            // A pricing refresh in this process (on demand or in the background) reaches clients as pricing_refreshed.
            string pricingDirectory = System.IO.Path.GetFullPath(Mux.Core.Settings.SettingsLoader.GetConfigDirectory());
            _PricingRefreshed = (sender, args) =>
            {
                if (String.Equals(System.IO.Path.GetFullPath(args.ConfigDirectory), pricingDirectory, StringComparison.Ordinal)) _ConfigEvents.PublishPricingRefreshed(args.Result);
            };
            Mux.Core.Pricing.PricingRefreshService.Refreshed += _PricingRefreshed;

            // Opportunistically evict stale large-file summary-cache entries on start and on a low-frequency
            // timer, so the cache never grows without bound; the sweep is best-effort and off the request path.
            _SummaryCacheTimer = new System.Threading.Timer(_ => EvictSummaryCache(), null, TimeSpan.FromSeconds(5), TimeSpan.FromHours(6));

            _Logger?.Invoke(_Header + "listening on " + BaseUrl);
        }

        private void EvictSummaryCache()
        {
            try
            {
                Mux.Core.Models.ContextSettings context = Mux.Core.Settings.SettingsLoader.LoadSettings().Context;
                if (context.SummaryCacheEnabled)
                {
                    new Mux.Core.Context.FileSummaryCache(null).Evict(context.SummaryCacheRetentionDays);
                }
            }
            catch (Exception)
            {
                // Best-effort background maintenance; never surface a failure.
            }
        }

        /// <summary>
        /// Stop the server.
        /// </summary>
        public void Stop()
        {
            // Stop the listener before cancelling the token it was started with. Watson 7.3 ends its accept loop on
            // cancellation and reports IsListening false without closing the socket, and neither Stop (skipped when
            // not listening) nor Dispose closes it afterwards, so a server started again on the same port in the same
            // process (POST /v3.0/api/restart under mux serve) failed with "Address already in use".
            try
            {
                if (_App != null && _App.IsListening) _App.Stop();
            }
            catch (Exception)
            {
                // Best-effort shutdown.
            }

            try
            {
                _TokenSource.Cancel();
            }
            catch (Exception)
            {
                // Best-effort shutdown.
            }
        }

        /// <summary>
        /// Release resources.
        /// </summary>
        public void Dispose()
        {
            if (_Disposed) return;
            Stop();
            try { _SummaryCacheTimer?.Dispose(); } catch (Exception) { }
            try { _StoreWatcher?.Dispose(); } catch (Exception) { }
            try { _ConfigWatch?.Dispose(); } catch (Exception) { }
            if (_PricingRefreshed != null) Mux.Core.Pricing.PricingRefreshService.Refreshed -= _PricingRefreshed;
            try { _Admin.Dispose(); } catch (Exception) { }
            try { _App?.Dispose(); } catch (Exception) { }
            if (_OwnsRuns) { try { _Runs.Dispose(); } catch (Exception) { } }
            try { _TokenSource.Dispose(); } catch (Exception) { }
            try { _Processes.Dispose(); } catch (Exception) { }
            _Disposed = true;
        }

        // Background processes started by web chats belong to this server; disposing it kills them all.
        private static Mux.Core.Processes.BackgroundProcessRegistry CreateProcessRegistry()
        {
            MuxSettings settings;
            try { settings = Mux.Core.Settings.SettingsLoader.LoadSettings(); } catch (Exception) { settings = new MuxSettings(); }
            return new Mux.Core.Processes.BackgroundProcessRegistry(settings.BackgroundProcessMaxConcurrent, settings.BackgroundProcessOutputBytes);
        }

        #endregion

        #region Private-Methods

        private void ConfigureServer(Webserver app)
        {
            // Not async: the gate sets the request id on this request's async flow (see LocalServerSecurity.PreRoute).
            // It stamps X-Request-Id, validates Host, applies CORS for listed origins, and authenticates, ending the
            // request itself with 400 or 429 when it must.
            app.Routes.PreRouting = (HttpContextBase ctx) =>
            {
                ctx.Timestamp.Start = DateTime.UtcNow;
                ctx.Response.ContentType = "application/json";
                return _Security.PreRoute(ctx);
            };

            app.Routes.PostRouting = async (HttpContextBase ctx) =>
            {
                ctx.Timestamp.End = DateTime.UtcNow;
                AuthTelemetry.RecordResponse(ctx);
                if (_Logger != null)
                {
                    // Watson has already stopped the request span here, and a stopped activity cannot be made
                    // current, so a short-lived stand-in parented to it (never exported: it is not created on an
                    // ActivitySource) carries the request's trace id onto the log record for trace-to-logs.
                    Activity? previous = Activity.Current;
                    Activity? standIn = null;
                    try
                    {
                        RequestContext? state = LocalServerSecurity.StateOf(ctx);
                        if (state?.Activity is Activity requestActivity)
                        {
                            standIn = new Activity("mux.request.log");
                            standIn.SetParentId(requestActivity.TraceId, requestActivity.SpanId, requestActivity.ActivityTraceFlags);
                            standIn.Start();
                        }

                        // Path only: query strings can carry ids or tokens, and this line may be exported to Loki.
                        _Logger.Invoke(
                            _Header + ctx.Request.Method + " " + ctx.Request.Url.RawWithoutQuery + " " +
                            ctx.Response.StatusCode + " " + (LocalServerSecurity.StateOf(ctx)?.RequestId ?? string.Empty));
                    }
                    catch (Exception)
                    {
                        // Best-effort request logging.
                    }
                    finally
                    {
                        standIn?.Dispose();
                        Activity.Current = previous;
                    }
                }

                await _Admin.CompleteRequestAsync(ctx, CancellationToken.None).ConfigureAwait(false);
            };

            app.Routes.AuthenticateRequest = (HttpContextBase ctx) => _Security.AuthenticateRequest(ctx, app.Routes.PostAuthentication);

            app.Routes.Preflight = (HttpContextBase ctx) => _Security.Preflight(ctx);

            // Publish the OpenAPI 3.0 document at /openapi.json and the Swagger UI at /swagger. Both are
            // registered in Watson's PreAuthentication group and carry no per-handler API-key check, so the
            // machine-readable docs and the UI are reachable without a key. Every documented operation still
            // advertises the bearer requirement so generated clients attach the key. See ApiDoc for the full
            // info block, tag groups, security scheme, component schemas, and per-route metadata.
            Documentation.ApiDoc.Configure(app, _Version);
        }

        private void RegisterRoutes(Webserver app)
        {
            string? apiKey = _Settings.ApiKey;
            Http.RouteBuilder routes = new Http.RouteBuilder(app, _Operations, _Logger);
            new HealthRoutes(_Version, _StartUtc).Register(routes);
            new AuthRoutes(_Security, _CloudPolicy).Register(routes);
            new EndpointRoutes(_EndpointsProvider, _Logger, _Admin).Register(routes);
            new SessionRoutes(_SessionStore, _Runs).Register(routes);
            new WorkspaceRoutes(apiKey, _SessionStore).Register(routes);
            ChatRoutes chat = new ChatRoutes(apiKey, _EndpointsProvider, _UsageRecorder, _SessionStore, _AllowInteractiveTools, _Checkpoints, _Runs, _Processes, _CloudPolicy);
            chat.Register(routes);
            new SessionCompactRoutes(apiKey, _SessionStore, _Runs, _EndpointsProvider).Register(routes);
            new SessionRetryRoutes(_SessionStore, _Runs, _Checkpoints).Register(routes);
            new ProcessRoutes(_Processes).Register(routes);
            new TrustRoutes(apiKey, () => chat.SkillsRuntime).Register(routes);
            new SearchProviderRoutes().Register(routes);
            new CloudRoutes(apiKey, this).Register(routes);
            new UpdateRoutes().Register(routes);
            new CheckpointRoutes(apiKey, _Checkpoints).Register(routes);
            new SettingsRoutes(apiKey, _Admin).Register(routes);
            new ApprovalRulesRoutes(_Admin).Register(routes);
            new RoutingRoutes(_Admin).Register(routes);
            new PaletteRoutes().Register(routes);
            new McpRoutes().Register(routes);
            new McpImportRoutes().Register(routes);
            new ConfigRoutes().Register(routes);
            new PromptCatalogRoutes().Register(routes);
            new ContextRoutes(apiKey, _EndpointsProvider).Register(routes);
            new MemoryRoutes().Register(routes);
            new WorktreeRoutes().Register(routes);
            new SkillPackRoutes().Register(routes);
            new SkillRoutes().Register(routes);
            new OverviewRoutes(apiKey, _EndpointsProvider, _SessionStore, _Version, _StartUtc).Register(routes);
            new UsageRoutes(_UsageQuery).Register(routes);
            new PricingSourceRoutes().Register(routes);
            new UsageEventRoutes(_UsageQuery).Register(routes);
            new RunRoutes(apiKey, _Runs).Register(routes);
            new RequestHistoryRoutes(_Admin).Register(routes);
            new AuditRoutes(_Admin).Register(routes);
            new SettingsAdminRoutes(_Admin).Register(routes);
        }

        private async Task DefaultRouteAsync(HttpContextBase ctx)
        {
            string path = ctx.Request.Url.RawWithoutQuery ?? string.Empty;

            // The React dashboard (Dashboard/DashboardAssets.cs): files under /dashboard/, and the application page for
            // /dashboard and its client-side routes. The page carries no secret: it signs in with a bootstrap code from
            // the URL fragment or a typed API key, which it exchanges for a session cookie at POST /v3.0/api/session.
            // Behind the Mux Cloud relay the forwarder's bearer key authenticates every call instead, and the page's
            // URLs are built under /m/{machineId}. These are low-level (raw file) responses, not JSON routes.
            if (path == "/")
            {
                string target = (RelayContext.IsRelayed(ctx) ? RelayContext.GetBasePath(ctx) : string.Empty) + "/dashboard/";
                ctx.Response.StatusCode = 302;
                ctx.Response.Headers.Add("Location", target);
                ctx.Response.Headers.Add("Cache-Control", "no-store");
                await ctx.Response.Send().ConfigureAwait(false);
                return;
            }

            if (path.Equals("/dashboard", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/dashboard/", StringComparison.OrdinalIgnoreCase))
            {
                string basePath = RelayContext.IsRelayed(ctx) ? RelayContext.GetBasePath(ctx) : string.Empty;
                DashboardAsset asset = DashboardAssets.Embedded.Resolve(path.Substring("/dashboard".Length), basePath);
                if (asset.StatusCode == 404)
                {
                    await LocalServerSecurity.SendErrorAsync(ctx, 404, Exceptions.ErrorCodes.NotFound, "No dashboard file matches " + path + ".").ConfigureAwait(false);
                    return;
                }

                ctx.Response.StatusCode = asset.StatusCode;
                ctx.Response.ContentType = asset.ContentType;
                ctx.Response.Headers.Add("Cache-Control", asset.CacheControl);
                ctx.Response.Headers.Add("X-Content-Type-Options", "nosniff");
                await ctx.Response.Send(asset.Content).ConfigureAwait(false);
                return;
            }

            await LocalServerSecurity.SendErrorAsync(ctx, 404, Exceptions.ErrorCodes.NotFound, "No route matches " + ctx.Request.Method + " " + path + ".").ConfigureAwait(false);
        }

        #endregion
    }
}
