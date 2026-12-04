namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Threading.Tasks;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;
    using Mux.Server.Security;
    using WatsonWebserver.Core;

    /// <summary>
    /// HTTP plumbing shared by the administration routes (request history, audit, settings administration, restart):
    /// the camelCase JSON writer, the <see cref="ErrorResponse"/> writer, authentication, list query parsing
    /// (<c>pageNumber</c>, <c>pageSize</c>, <c>sortBy</c>, <c>sortDir</c>), typed query values, and the handler wrapper
    /// that turns <see cref="ApiValidationException"/> into <c>400</c> and anything else into <c>500</c>.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class AdminHttp
    {
        #region Public-Members

        /// <summary>
        /// The serializer options for every administration response: camelCase, nulls omitted, enums as camelCase strings.
        /// </summary>
        public static JsonSerializerOptions JsonOptions { get; } = BuildOptions();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Run a handler: answer <c>401</c> when the request is not authenticated, <c>400</c> for an
        /// <see cref="ApiValidationException"/>, and <c>500</c> for any other failure.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="handler">The handler.</param>
        /// <returns>Task.</returns>
        public static async Task RunAsync(HttpContextBase ctx, Func<Task> handler)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            RequestState? state = LocalServerSecurity.StateOf(ctx);
            if (state == null || !state.Authenticated)
            {
                await SendErrorAsync(ctx, 401, Error(ErrorCodes.Unauthorized, "Authentication required.")).ConfigureAwait(false);
                return;
            }

            try
            {
                await handler().ConfigureAwait(false);
            }
            catch (ApiValidationException e)
            {
                ErrorResponse error = Error(e.Code, e.Message, e.Errors.Count == 1 ? e.Errors[0].Field : null);
                error.Errors = e.Errors;
                await SendErrorAsync(ctx, 400, error).ConfigureAwait(false);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                await SendErrorAsync(ctx, 500, Error(ErrorCodes.InternalServerError, "The request failed: " + e.Message)).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Build an error body for the current request.
        /// </summary>
        /// <param name="code">A code from <see cref="Exceptions.ErrorCodes"/> or <see cref="AdministrationErrorCodes"/>.</param>
        /// <param name="message">The English message.</param>
        /// <param name="field">The field the error is about, or null.</param>
        /// <returns>The body; the request id is filled in when it is sent.</returns>
        public static ErrorResponse Error(string code, string message, string? field = null)
        {
            return new ErrorResponse { Code = code, Message = message, Field = field, RequestId = RequestIdScope.Current };
        }

        /// <summary>
        /// Send a JSON body.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="status">HTTP status.</param>
        /// <param name="body">The body; null sends no body.</param>
        /// <returns>Task.</returns>
        public static Task SendJsonAsync(HttpContextBase ctx, int status, object? body)
        {
            ctx.Response.StatusCode = status;
            if (body == null) return ctx.Response.Send(ctx.Token);
            ctx.Response.ContentType = "application/json";
            return ctx.Response.Send(JsonSerializer.Serialize(body, body.GetType(), JsonOptions), ctx.Token);
        }

        /// <summary>
        /// Send an error body. The request id is filled in when missing.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="status">HTTP status.</param>
        /// <param name="error">The error.</param>
        /// <returns>Task.</returns>
        public static Task SendErrorAsync(HttpContextBase ctx, int status, ErrorResponse error)
        {
            if (error.RequestId == null) error.RequestId = LocalServerSecurity.StateOf(ctx)?.RequestId;
            return SendJsonAsync(ctx, status, error);
        }

        /// <summary>
        /// A path parameter, for example <c>id</c> of <c>/v3.0/api/audit/{id}</c>.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">The parameter name.</param>
        /// <returns>The value; empty when absent.</returns>
        public static string PathValue(HttpContextBase ctx, string name)
        {
            return Uri.UnescapeDataString(ctx.Request.Url?.Parameters?[name] ?? string.Empty);
        }

        /// <summary>
        /// A query parameter, percent-decoded, or null when absent or blank.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">The parameter name.</param>
        /// <returns>The trimmed value or null.</returns>
        public static string? Query(HttpContextBase ctx, string name)
        {
            string? value = ctx.Request.Query?.Elements?[name];
            if (String.IsNullOrWhiteSpace(value)) return null;
            try { value = Uri.UnescapeDataString(value); }
            catch (UriFormatException) { }
            return String.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// An integer query parameter.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">The parameter name.</param>
        /// <returns>The value, or null when absent.</returns>
        /// <exception cref="ApiValidationException">The value is not an integer.</exception>
        public static int? QueryInt(HttpContextBase ctx, string name)
        {
            string? value = Query(ctx, name);
            if (value == null) return null;
            if (!Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) throw new ApiValidationException(name, "Invalid", name + " must be an integer.");
            return parsed;
        }

        /// <summary>
        /// A number query parameter.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">The parameter name.</param>
        /// <returns>The value, or null when absent.</returns>
        /// <exception cref="ApiValidationException">The value is not a finite number.</exception>
        public static double? QueryDouble(HttpContextBase ctx, string name)
        {
            string? value = Query(ctx, name);
            if (value == null) return null;
            if (!Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) || !Double.IsFinite(parsed)) throw new ApiValidationException(name, "Invalid", name + " must be a number.");
            return parsed;
        }

        /// <summary>
        /// A boolean query parameter.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">The parameter name.</param>
        /// <returns>The value, or null when absent.</returns>
        /// <exception cref="ApiValidationException">The value is not true or false.</exception>
        public static bool? QueryBool(HttpContextBase ctx, string name)
        {
            string? value = Query(ctx, name);
            if (value == null) return null;
            if (!Boolean.TryParse(value, out bool parsed)) throw new ApiValidationException(name, "Invalid", name + " must be true or false.");
            return parsed;
        }

        /// <summary>
        /// A UTC time query parameter in ISO 8601.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">The parameter name.</param>
        /// <returns>The UTC time, or null when absent.</returns>
        /// <exception cref="ApiValidationException">The value is not an ISO 8601 time.</exception>
        public static DateTime? QueryUtc(HttpContextBase ctx, string name)
        {
            string? value = Query(ctx, name);
            if (value == null) return null;
            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime parsed)) throw new ApiValidationException(name, "Invalid", name + " must be an ISO 8601 time, for example 2026-12-03T00:00:00Z.");
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        /// <summary>
        /// Parse <c>pageNumber</c>, <c>pageSize</c>, <c>sortBy</c>, and <c>sortDir</c>.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="sortFields">The fields <c>sortBy</c> may name.</param>
        /// <returns>The query.</returns>
        /// <exception cref="ApiValidationException">A value is invalid.</exception>
        public static ListQuery ParseListQuery(HttpContextBase ctx, IReadOnlyList<string> sortFields)
        {
            ListQuery query = new ListQuery();
            int? number = QueryInt(ctx, "pageNumber");
            if (number.HasValue)
            {
                if (number.Value < 1) throw new ApiValidationException("pageNumber", "OutOfRange", "pageNumber must be 1 or more.");
                query.PageNumber = number.Value;
            }

            int? size = QueryInt(ctx, "pageSize");
            if (size.HasValue)
            {
                if (size.Value < 1 || size.Value > 1000) throw new ApiValidationException("pageSize", "OutOfRange", "pageSize must be between 1 and 1000.");
                query.PageSize = size.Value;
            }

            string? sortBy = Query(ctx, "sortBy");
            if (sortBy != null)
            {
                string? match = null;
                foreach (string field in sortFields)
                {
                    if (String.Equals(field, sortBy, StringComparison.OrdinalIgnoreCase)) match = field;
                }

                if (match == null) throw new ApiValidationException("sortBy", "UnsupportedSort", "sortBy must be one of " + String.Join(", ", sortFields) + ".");
                query.SortBy = match;
            }

            string? direction = Query(ctx, "sortDir");
            if (direction != null)
            {
                if (direction.Equals("asc", StringComparison.OrdinalIgnoreCase)) query.SortDirection = SortDirectionEnum.Ascending;
                else if (direction.Equals("desc", StringComparison.OrdinalIgnoreCase)) query.SortDirection = SortDirectionEnum.Descending;
                else throw new ApiValidationException("sortDir", "Invalid", "sortDir must be asc or desc.");
            }

            return query;
        }

        /// <summary>
        /// Check that <c>toUtc</c> is after <c>fromUtc</c> when both are present.
        /// </summary>
        /// <param name="fromUtc">Range start.</param>
        /// <param name="toUtc">Range end.</param>
        /// <exception cref="ApiValidationException">toUtc is not after fromUtc.</exception>
        public static void CheckRange(DateTime? fromUtc, DateTime? toUtc)
        {
            if (fromUtc.HasValue && toUtc.HasValue && toUtc.Value <= fromUtc.Value) throw new ApiValidationException("toUtc", "Invalid", "toUtc must be after fromUtc.");
        }

        #endregion

        #region Private-Methods

        private static JsonSerializerOptions BuildOptions()
        {
            JsonSerializerOptions options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DictionaryKeyPolicy = null,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };
            options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            return options;
        }

        #endregion
    }
}
