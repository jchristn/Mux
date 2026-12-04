namespace Mux.Server.Http
{
    using System;
    using System.Globalization;
    using System.Threading.Tasks;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;
    using Mux.Server.Security;
    using WatsonWebserver.Core;

    /// <summary>
    /// Helpers every route handler uses: read the typed request context, read query and path values and JSON bodies, and
    /// send JSON with an explicit status. Handlers throw <see cref="MuxApiException"/> subclasses for failures; the route
    /// wrapper in <see cref="RouteBuilder"/> turns them into <see cref="ErrorResponse"/> bodies.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class Api
    {
        #region Public-Methods

        /// <summary>
        /// The request's context. A request that did not pass through pre-routing (a unit test calling a handler
        /// directly) gets a fresh, unauthenticated one.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>The context; never null.</returns>
        /// <exception cref="ArgumentNullException">ctx is null.</exception>
        public static RequestContext Context(HttpContextBase ctx)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            RequestContext? existing = LocalServerSecurity.StateOf(ctx);
            if (existing != null) return existing;
            RequestContext created = new RequestContext { RequestId = RequestIdScope.Current ?? String.Empty };
            ctx.Metadata = created;
            return created;
        }

        /// <summary>
        /// Send a JSON value with an explicit status.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="status">HTTP status.</param>
        /// <param name="value">The value; null sends <c>null</c>.</param>
        /// <returns>Task.</returns>
        public static async Task SendJsonAsync(HttpContextBase ctx, int status, object? value)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (ctx.Response.ResponseStarted) return;
            if (value is ErrorResponse error) ErrorLocalizer.Apply(ctx, error);
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            await ctx.Response.Send(ServerJson.Serialize(value), ctx.Token).ConfigureAwait(false);
        }

        /// <summary>
        /// Send <c>200 OK</c> with a JSON value.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="value">The value.</param>
        /// <returns>Task.</returns>
        public static Task OkAsync(HttpContextBase ctx, object? value)
        {
            return SendJsonAsync(ctx, 200, value);
        }

        /// <summary>
        /// Send <c>201 Created</c> with a JSON value.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="value">The created record.</param>
        /// <returns>Task.</returns>
        public static Task CreatedAsync(HttpContextBase ctx, object? value)
        {
            return SendJsonAsync(ctx, 201, value);
        }

        /// <summary>
        /// Send an error body built from an API exception, with <c>Retry-After</c> when it carries one.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="exception">The failure.</param>
        /// <returns>Task.</returns>
        public static Task SendErrorAsync(HttpContextBase ctx, MuxApiException exception)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (exception == null) throw new ArgumentNullException(nameof(exception));
            if (exception is AccessDeniedException denied) AuthTelemetry.SetDenialReason(ctx, AuthTelemetry.ReasonFor(denied));
            if (exception.RetryAfterSeconds.HasValue && !ctx.Response.ResponseStarted)
            {
                ctx.Response.Headers.Add("Retry-After", exception.RetryAfterSeconds.Value.ToString(CultureInfo.InvariantCulture));
            }

            return SendJsonAsync(ctx, ErrorMapper.StatusCode(exception), ErrorMapper.ToResponse(exception, RequestIdOf(ctx)));
        }

        /// <summary>
        /// Send an error body with an explicit status and code.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="status">HTTP status.</param>
        /// <param name="code">Stable code from <see cref="ErrorCodes"/>.</param>
        /// <param name="message">English message.</param>
        /// <returns>Task.</returns>
        public static Task SendErrorAsync(HttpContextBase ctx, int status, string code, string message)
        {
            return SendJsonAsync(ctx, status, new ErrorResponse { Code = code, Message = message, RequestId = RequestIdOf(ctx) });
        }

        /// <summary>
        /// Read the JSON body as a typed request. A blank body yields a new instance.
        /// </summary>
        /// <typeparam name="T">Request type.</typeparam>
        /// <param name="ctx">The request.</param>
        /// <returns>The request; never null.</returns>
        /// <exception cref="InvalidInputException">The body is not valid JSON for the type.</exception>
        public static T ReadJson<T>(HttpContextBase ctx) where T : class, new()
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            return ServerJson.Deserialize<T>(ctx.Request.DataAsString);
        }

        /// <summary>
        /// A query-string value, or null when absent or empty.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name (case-sensitive).</param>
        /// <returns>The value or null.</returns>
        public static string? Query(HttpContextBase ctx, string name)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            string? value = ctx.Request.Query?.Elements?[name];
            return String.IsNullOrEmpty(value) ? null : value;
        }

        /// <summary>
        /// A query-string value with any percent-encoding left by the transport decoded once (paths, labels, and tags
        /// may arrive still encoded), or null when absent or empty.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name.</param>
        /// <returns>The decoded value or null.</returns>
        public static string? DecodedQuery(HttpContextBase ctx, string name)
        {
            string? value = Query(ctx, name);
            if (value == null || value.IndexOf('%', StringComparison.Ordinal) < 0) return value;
            try
            {
                return Uri.UnescapeDataString(value);
            }
            catch (UriFormatException)
            {
                return value;
            }
        }

        /// <summary>
        /// A required query-string value.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name.</param>
        /// <returns>The value.</returns>
        /// <exception cref="InvalidInputException">The value is missing or blank.</exception>
        public static string RequiredQuery(HttpContextBase ctx, string name)
        {
            string? value = Query(ctx, name);
            if (String.IsNullOrWhiteSpace(value)) throw InvalidInputException.Required(name);
            return value;
        }

        /// <summary>
        /// A path parameter from the route template (URL-decoded).
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name in the template, for example <c>id</c>.</param>
        /// <returns>The value.</returns>
        /// <exception cref="ResourceNotFoundException">The parameter is missing or blank.</exception>
        public static string Path(HttpContextBase ctx, string name)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            string? raw = ctx.Request.Url?.Parameters?[name];
            if (String.IsNullOrWhiteSpace(raw)) throw new ResourceNotFoundException("The '" + name + "' path segment is missing.");
            try
            {
                return Uri.UnescapeDataString(raw);
            }
            catch (UriFormatException)
            {
                return raw;
            }
        }

        /// <summary>
        /// The <c>If-Match</c> revision with surrounding quotes and a weak prefix removed, or null.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>The revision or null.</returns>
        public static string? IfMatch(HttpContextBase ctx)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            string? value = ctx.Request.Headers?["If-Match"];
            if (String.IsNullOrWhiteSpace(value)) return null;
            string trimmed = value.Trim();
            if (trimmed.StartsWith("W/", StringComparison.Ordinal)) trimmed = trimmed.Substring(2);
            return trimmed.Trim('"');
        }

        #endregion

        #region Private-Methods

        private static string? RequestIdOf(HttpContextBase ctx)
        {
            string? id = LocalServerSecurity.StateOf(ctx)?.RequestId;
            return String.IsNullOrEmpty(id) ? RequestIdScope.Current : id;
        }

        #endregion
    }
}
