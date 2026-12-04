namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Collections.Specialized;
    using System.Text;
    using Mux.Core;
    using Mux.Core.Helpers;
    using Mux.Core.Models;
    using Mux.Server.Models;
    using Mux.Server.Security;
    using WatsonWebserver.Core;

    /// <summary>
    /// Builds a <see cref="RequestHistoryEntry"/> from a finished request, applying <see cref="RequestCapturePolicy"/>:
    /// credential headers and query parameters redacted, excluded bodies dropped (lengths kept), and kept bodies
    /// truncated to <see cref="RequestHistorySettings.MaxBodyBytes"/>. Streamed responses (chunked or Server-Sent
    /// Events) record no response body.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class RequestCapture
    {
        #region Private-Members

        // A request body larger than this is never read just for history (the handler may not have read it).
        private const long _MaxReadBytes = 8L * 1024 * 1024;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Build the entry for a finished request, or null when the request is not recorded.
        /// </summary>
        /// <param name="ctx">The request, after its response was sent.</param>
        /// <param name="settings">The request history settings in effect.</param>
        /// <returns>The entry, or null.</returns>
        public static RequestHistoryEntry? Build(HttpContextBase ctx, RequestHistorySettings settings)
        {
            if (ctx == null || settings == null || !settings.Enabled) return null;
            string path = ctx.Request?.Url?.RawWithoutQuery ?? string.Empty;
            if (!RequestCapturePolicy.ShouldCapture(path)) return null;

            string method = ctx.Request!.Method.ToString().ToUpperInvariant();
            RequestContext? state = LocalServerSecurity.StateOf(ctx);
            bool excluded = RequestCapturePolicy.BodiesExcluded(method, path);
            RequestHistoryEntry entry = new RequestHistoryEntry
            {
                Id = IdGenerator.NewId(Constants.RequestHistoryIdPrefix),
                RequestId = state?.RequestId ?? string.Empty,
                Method = method,
                Path = Truncate(path, 2048),
                Query = Truncate(RequestCapturePolicy.RedactQuery(ctx.Request.Query?.Querystring), 2048),
                StatusCode = ctx.Response.StatusCode,
                DurationMs = DurationOf(ctx),
                RequestBytes = Math.Max(0, ctx.Request.ContentLength),
                SourceIp = Truncate(LocalServerSecurity.SourceOf(ctx), 64),
                UserAgent = Truncate(ctx.Request.Headers?["User-Agent"] ?? string.Empty, 500),
                AuthScheme = (state?.Scheme ?? AuthSchemeEnum.None).ToString().ToLowerInvariant(),
                IsRelayed = RelayContext.IsRelayed(ctx),
                RequestHeaders = Redact(ctx.Request.Headers),
                ResponseHeaders = Redact(ctx.Response.Headers),
                BodiesExcluded = excluded,
                CreatedUtc = DateTime.UtcNow
            };

            byte[]? response = ResponseBytes(ctx);
            entry.ResponseBytes = response?.LongLength ?? 0;
            if (excluded) return entry;

            entry.RequestBody = Cap(RequestBytesOf(ctx), settings.MaxBodyBytes, out bool requestTruncated);
            entry.RequestBodyTruncated = requestTruncated;
            entry.ResponseBody = Cap(response, settings.MaxBodyBytes, out bool responseTruncated);
            entry.ResponseBodyTruncated = responseTruncated;
            return entry;
        }

        /// <summary>
        /// Copy headers, redacting credentials (<see cref="RequestCapturePolicy.IsSecretHeader"/>).
        /// </summary>
        /// <param name="headers">The headers; null is empty.</param>
        /// <returns>The copy, case-insensitive by name.</returns>
        public static Dictionary<string, string> Redact(NameValueCollection? headers)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (headers == null) return result;
            foreach (string? key in headers.AllKeys)
            {
                if (String.IsNullOrEmpty(key)) continue;
                result[key] = RequestCapturePolicy.IsSecretHeader(key) ? RequestCapturePolicy.Redacted : Truncate(headers[key] ?? string.Empty, 2048);
            }

            return result;
        }

        #endregion

        #region Private-Methods

        private static double DurationOf(HttpContextBase ctx)
        {
            try
            {
                return Math.Max(0, ctx.Timestamp?.TotalMs ?? 0);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static byte[]? RequestBytesOf(HttpContextBase ctx)
        {
            try
            {
                long length = ctx.Request.ContentLength;
                if (length <= 0 || length > _MaxReadBytes) return null;
                return ctx.Request.DataAsBytes;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static byte[]? ResponseBytes(HttpContextBase ctx)
        {
            try
            {
                if (ctx.Response.ChunkedTransfer || ctx.Response.ServerSentEvents) return null;
                return ctx.Response.DataAsBytes;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string Cap(byte[]? body, int max, out bool truncated)
        {
            truncated = false;
            if (body == null || body.Length == 0 || max <= 0)
            {
                truncated = body != null && body.Length > 0;
                return string.Empty;
            }

            if (body.Length <= max) return Encoding.UTF8.GetString(body);
            truncated = true;
            return Encoding.UTF8.GetString(body, 0, max);
        }

        private static string Truncate(string? value, int max)
        {
            if (String.IsNullOrEmpty(value)) return string.Empty;
            return value.Length <= max ? value : value.Substring(0, max);
        }

        #endregion
    }
}
