namespace Mux.Server.Http
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Runs a handler that returns its body as an object (Watson's <see cref="ApiRequest"/> style) under the
    /// <see cref="RouteBuilder"/> contract: the body is sent as camelCase JSON with the status the handler set, a
    /// returned <see cref="ApiError"/> becomes an <see cref="ErrorResponse"/>, and a <see cref="IPageable"/> collection
    /// is sent as one page.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class ResultRoutes
    {
        #region Private-Members

        private static readonly ISerializationHelper _Serializer = new DefaultSerializationHelper();
        private static readonly HashSet<string> _KnownCodes = new HashSet<string>(StringComparer.Ordinal)
        {
            ErrorCodes.BadRequest, ErrorCodes.ValidationFailed, ErrorCodes.InvalidHost, ErrorCodes.Unauthorized,
            ErrorCodes.Forbidden, ErrorCodes.OriginNotAllowed, ErrorCodes.NotFound, ErrorCodes.Conflict,
            ErrorCodes.ProtectedRecord, ErrorCodes.PreconditionFailed, ErrorCodes.BodyTooLarge,
            ErrorCodes.ClientUpgradeRequired, ErrorCodes.TooManyAttempts, ErrorCodes.InternalServerError,
            ErrorCodes.UpstreamError, ErrorCodes.Unavailable
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Run the handler and send what it returns.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="handler">The handler.</param>
        /// <returns>Task.</returns>
        /// <exception cref="ArgumentNullException">ctx or handler is null.</exception>
        public static async Task RunAsync(HttpContextBase ctx, Func<ApiRequest, Task<object>> handler)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            ApiRequest request = new ApiRequest(ctx, _Serializer, null, ctx.Token);
            object? result = await handler(request).ConfigureAwait(false);
            await SendAsync(ctx, result).ConfigureAwait(false);
        }

        /// <summary>
        /// Send a handler's result.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="result">The result.</param>
        /// <returns>Task.</returns>
        public static Task SendAsync(HttpContextBase ctx, object? result)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (ctx.Response.ResponseStarted || ctx.Response.ServerSentEvents || ctx.Response.ChunkedTransfer) return Task.CompletedTask;
            int status = ctx.Response.StatusCode <= 0 ? 200 : ctx.Response.StatusCode;
            if (result is ApiError error)
            {
                if (status < 400) status = String.Equals(error.Error, ErrorCodes.Unauthorized, StringComparison.Ordinal) ? 401 : 400;
                return Api.SendJsonAsync(ctx, status, ToResponse(ctx, status, error));
            }

            if (result is IPageable pageable) return Api.SendJsonAsync(ctx, status, pageable.ToPage(ctx));
            if (result is string text)
            {
                ctx.Response.StatusCode = status;
                if (String.IsNullOrEmpty(ctx.Response.ContentType)) ctx.Response.ContentType = "text/plain";
                return ctx.Response.Send(text, ctx.Token);
            }

            return Api.SendJsonAsync(ctx, status, result);
        }

        #endregion

        #region Private-Methods

        private static ErrorResponse ToResponse(HttpContextBase ctx, int status, ApiError error)
        {
            string code = _KnownCodes.Contains(error.Error) ? error.Error : CodeFor(status);
            return new ErrorResponse
            {
                Code = code,
                Message = error.Message,
                RequestId = Api.Context(ctx).RequestId,
                DetailCode = String.Equals(code, error.Error, StringComparison.Ordinal) || String.IsNullOrEmpty(error.Error) ? null : error.Error
            };
        }

        private static string CodeFor(int status)
        {
            switch (status)
            {
                case 401: return ErrorCodes.Unauthorized;
                case 403: return ErrorCodes.Forbidden;
                case 404: return ErrorCodes.NotFound;
                case 409: return ErrorCodes.Conflict;
                case 412: return ErrorCodes.PreconditionFailed;
                case 413: return ErrorCodes.BodyTooLarge;
                case 429: return ErrorCodes.TooManyAttempts;
                case 502: return ErrorCodes.UpstreamError;
                case 503: return ErrorCodes.Unavailable;
                default: return status >= 500 ? ErrorCodes.InternalServerError : ErrorCodes.BadRequest;
            }
        }

        #endregion
    }
}
