namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core;
    using Mux.Core.Helpers;
    using Mux.Server.Models;
    using Mux.Server.Security;
    using WatsonWebserver.Core;

    /// <summary>
    /// Writes audit records. Routes that change security-relevant state (settings, restart) call
    /// <see cref="RecordAsync"/> directly; <see cref="ObserveAsync"/> runs after every request and records sign-in and
    /// sign-out, Mux Cloud sign-in and sign-out, the endpoint sync unlock, and every <c>401</c>, <c>403</c>, and
    /// <c>429</c>. Denials are recorded for each source address up to <see cref="DenialsPerSourcePerMinute"/>; the rest
    /// are dropped so a flood cannot fill the log. Records carry names and ids, never credentials or setting values.
    /// A failed write is logged and never fails the request.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class AuditRecorder
    {
        #region Public-Members

        /// <summary>
        /// Result of an event that succeeded.
        /// </summary>
        public const string Success = "success";

        /// <summary>
        /// Result of an event that failed, for example a wrong credential.
        /// </summary>
        public const string Failure = "failure";

        /// <summary>
        /// Result of an event the server refused, for example a rate limit or a policy.
        /// </summary>
        public const string Denied = "denied";

        /// <summary>
        /// The store records are written to.
        /// </summary>
        public AuditStore Store { get; }

        /// <summary>
        /// Most denial records (401, 403, 429, refused WebSockets) kept per source address per minute. Clamped to
        /// 1-10000. Defaults to 30.
        /// </summary>
        public int DenialsPerSourcePerMinute
        {
            get { return _DenialsPerSourcePerMinute; }
            set { _DenialsPerSourcePerMinute = Math.Clamp(value, 1, 10000); }
        }

        #endregion

        #region Private-Members

        private readonly Action<string>? _Logger;
        private readonly object _Sync = new object();
        private readonly Dictionary<string, int> _DenialCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private long _DenialMinute;
        private int _DenialsPerSourcePerMinute = 30;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="store">The audit store.</param>
        /// <param name="logger">Optional sink for write failures.</param>
        /// <exception cref="ArgumentNullException">store is null.</exception>
        public AuditRecorder(AuditStore store, Action<string>? logger = null)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            _Logger = logger;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Record an event, taking the request fields (request id, trace id, scheme, relay marker, method, path, source)
        /// from the request when one is given.
        /// </summary>
        /// <param name="eventType">One of <see cref="AuditEventTypes"/>.</param>
        /// <param name="result"><see cref="Success"/>, <see cref="Failure"/>, or <see cref="Denied"/>.</param>
        /// <param name="ctx">The request, or null for an event outside a request.</param>
        /// <param name="resource">What the event is about, or null.</param>
        /// <param name="detail">Non-secret detail, or null.</param>
        /// <param name="reason">A short stable reason for failures and denials, or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The record written, or null when the write failed.</returns>
        public async Task<AuditRecord?> RecordAsync(string eventType, string result, HttpContextBase? ctx, string? resource, string? detail, string? reason, CancellationToken token)
        {
            AuditRecord record = Build(eventType, result, ctx, resource, detail, reason);
            try
            {
                await Store.InsertAsync(record, token).ConfigureAwait(false);
                return record;
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                _Logger?.Invoke("[MuxServer] audit write failed: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// Record what a finished request means for the audit log, if anything.
        /// </summary>
        /// <param name="ctx">The request, after its response was sent.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The record written, or null when the request is not an audit event (or a denial was dropped).</returns>
        public Task<AuditRecord?> ObserveAsync(HttpContextBase ctx, CancellationToken token)
        {
            if (ctx?.Request?.Url == null) return Task.FromResult<AuditRecord?>(null);
            string path = (ctx.Request.Url.RawWithoutQuery ?? string.Empty).TrimEnd('/');
            string method = ctx.Request.Method.ToString().ToUpperInvariant();
            int status = ctx.Response.StatusCode;
            bool ok = status >= 200 && status < 400;

            if (status == 429)
            {
                return AllowDenial(ctx) ? RecordAsync(AuditEventTypes.AuthRateLimited, Denied, ctx, null, null, "too_many_failures", token) : Task.FromResult<AuditRecord?>(null);
            }

            string? routeEvent = RouteEvent(method, path);
            if (routeEvent != null)
            {
                if (!ok && !AllowDenial(ctx)) return Task.FromResult<AuditRecord?>(null);
                return RecordAsync(routeEvent, ok ? Success : Failure, ctx, null, null, ok ? null : ReasonFor(ctx, status), token);
            }

            if (status == 401 && AllowDenial(ctx)) return RecordAsync(AuditEventTypes.AuthFailure, Failure, ctx, null, null, ReasonFor(ctx, status), token);
            if (status == 403 && AllowDenial(ctx)) return RecordAsync(AuditEventTypes.AccessDenied, Denied, ctx, null, null, "forbidden", token);
            return Task.FromResult<AuditRecord?>(null);
        }

        /// <summary>
        /// Record a refused WebSocket upgrade.
        /// </summary>
        /// <param name="ctx">The upgrade request.</param>
        /// <param name="reason">A short stable reason, for example <c>missing_credential</c>.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The record written, or null when dropped or the write failed.</returns>
        public Task<AuditRecord?> RecordWebSocketDenialAsync(HttpContextBase ctx, string reason, CancellationToken token)
        {
            if (ctx == null || !AllowDenial(ctx)) return Task.FromResult<AuditRecord?>(null);
            return RecordAsync(AuditEventTypes.WebSocketDenied, Denied, ctx, null, null, reason, token);
        }

        #endregion

        #region Private-Methods

        private static AuditRecord Build(string eventType, string result, HttpContextBase? ctx, string? resource, string? detail, string? reason)
        {
            AuditRecord record = new AuditRecord
            {
                Id = IdGenerator.NewId(Constants.AuditRecordIdPrefix),
                EventType = eventType ?? string.Empty,
                Result = result ?? string.Empty,
                Reason = reason ?? string.Empty,
                Resource = resource ?? string.Empty,
                Detail = detail ?? string.Empty,
                Principal = "anonymous",
                AuthScheme = "none",
                CreatedUtc = DateTime.UtcNow
            };

            if (ctx?.Request == null) return record;
            RequestContext? state = LocalServerSecurity.StateOf(ctx);
            record.RequestId = state?.RequestId ?? RequestIdScope.Current ?? string.Empty;
            record.TraceId = state?.Activity?.TraceId.ToString() ?? string.Empty;
            record.Principal = state != null && state.Authenticated ? "local-user" : "anonymous";
            record.AuthScheme = (state?.Scheme ?? AuthSchemeEnum.None).ToString().ToLowerInvariant();
            record.IsRelayed = RelayContext.IsRelayed(ctx);
            record.Method = ctx.Request.Method.ToString().ToUpperInvariant();
            record.Path = ctx.Request.Url?.RawWithoutQuery ?? string.Empty;
            record.SourceIp = LocalServerSecurity.SourceOf(ctx);
            record.StatusCode = ctx.Response?.StatusCode ?? 0;
            return record;
        }

        private static string? RouteEvent(string method, string path)
        {
            if (method == "POST" && path.Equals("/v3.0/api/session", StringComparison.OrdinalIgnoreCase)) return AuditEventTypes.SignIn;
            if (method == "DELETE" && path.Equals("/v3.0/api/session", StringComparison.OrdinalIgnoreCase)) return AuditEventTypes.SignOut;
            if (method == "POST" && path.Equals("/v3.0/api/cloud/login", StringComparison.OrdinalIgnoreCase)) return AuditEventTypes.CloudSignIn;
            if (method == "POST" && path.Equals("/v3.0/api/cloud/logout", StringComparison.OrdinalIgnoreCase)) return AuditEventTypes.CloudSignOut;
            if (method == "POST" && path.Equals("/v3.0/api/endpoint-sync/unlock", StringComparison.OrdinalIgnoreCase)) return AuditEventTypes.SyncUnlocked;
            return null;
        }

        private static string ReasonFor(HttpContextBase ctx, int status)
        {
            if (status == 401) return String.IsNullOrEmpty(ctx.Request.Headers?["Authorization"]) && String.IsNullOrEmpty(ctx.Request.Headers?["Cookie"]) && !IsSignIn(ctx) ? "missing_credential" : "invalid_credential";
            if (status == 403) return "forbidden";
            if (status == 429) return "too_many_failures";
            return "status_" + status;
        }

        private static bool IsSignIn(HttpContextBase ctx)
        {
            return String.Equals((ctx.Request.Url?.RawWithoutQuery ?? string.Empty).TrimEnd('/'), "/v3.0/api/session", StringComparison.OrdinalIgnoreCase);
        }

        private bool AllowDenial(HttpContextBase ctx)
        {
            string source = LocalServerSecurity.SourceOf(ctx);
            long minute = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute;
            lock (_Sync)
            {
                if (minute != _DenialMinute)
                {
                    _DenialMinute = minute;
                    _DenialCounts.Clear();
                }

                _DenialCounts.TryGetValue(source, out int count);
                if (count >= _DenialsPerSourcePerMinute) return false;
                _DenialCounts[source] = count + 1;
                return true;
            }
        }

        #endregion
    }
}
