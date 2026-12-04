namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Helpers for the administration suites: send a call to a <see cref="LocalServerFixture"/> and parse the JSON
    /// answer, and wait for a recorded request or audit event to appear (capture runs just after the response).
    /// </summary>
    public static class AdminApi
    {
        #region Public-Methods

        /// <summary>
        /// Send a request with the fixture's key and parse the body.
        /// </summary>
        /// <param name="f">The fixture.</param>
        /// <param name="method">The method.</param>
        /// <param name="path">The path and query.</param>
        /// <param name="json">The JSON body, or null.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The status and the parsed body (an empty object when there is none).</returns>
        public static async Task<AdminApiResult> CallAsync(LocalServerFixture f, HttpMethod method, string path, string? json, CancellationToken ct)
        {
            return await CallAsync(f, method, path, json, f.Key, null, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Send a request and parse the body.
        /// </summary>
        /// <param name="f">The fixture.</param>
        /// <param name="method">The method.</param>
        /// <param name="path">The path and query.</param>
        /// <param name="json">The JSON body, or null.</param>
        /// <param name="bearer">The bearer key, or null.</param>
        /// <param name="headers">Extra headers, or null.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The status and the parsed body (an empty object when there is none).</returns>
        public static async Task<AdminApiResult> CallAsync(LocalServerFixture f, HttpMethod method, string path, string? json, string? bearer, Dictionary<string, string>? headers, CancellationToken ct)
        {
            using HttpResponseMessage response = await f.SendAsync(method, path, bearer, json, headers, ct).ConfigureAwait(false);
            string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            string requestId = response.Headers.TryGetValues("X-Request-Id", out IEnumerable<string>? ids) ? String.Join(",", ids) : string.Empty;
            JsonElement body = String.IsNullOrWhiteSpace(text) ? JsonDocument.Parse("{}").RootElement.Clone() : JsonDocument.Parse(text).RootElement.Clone();
            return new AdminApiResult((int)response.StatusCode, body, text, requestId);
        }

        /// <summary>
        /// Poll a list route until an item matches, up to five seconds.
        /// </summary>
        /// <param name="f">The fixture.</param>
        /// <param name="path">The list path and query.</param>
        /// <param name="match">The predicate over an item.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The matching item, or null on timeout.</returns>
        public static async Task<JsonElement?> WaitForItemAsync(LocalServerFixture f, string path, Func<JsonElement, bool> match, CancellationToken ct)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                AdminApiResult page = await CallAsync(f, HttpMethod.Get, path, null, ct).ConfigureAwait(false);
                if (page.Status == 200 && page.Body.TryGetProperty("items", out JsonElement items))
                {
                    foreach (JsonElement item in items.EnumerateArray())
                    {
                        if (match(item)) return item.Clone();
                    }
                }

                await Task.Delay(50, ct).ConfigureAwait(false);
            }

            return null;
        }

        /// <summary>
        /// A string property, or empty.
        /// </summary>
        /// <param name="element">The object.</param>
        /// <param name="name">The property.</param>
        /// <returns>The value or empty.</returns>
        public static string Str(JsonElement element, string name)
        {
            return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
        }

        #endregion
    }
}
