namespace Mux.Core.Pricing.Weathertop
{
    using System;
    using System.Globalization;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// A small HTTP client for the Weathertop JSON API. It sends no key and no user data, honors a <c>429</c> answer's
    /// <c>Retry-After</c> up to <see cref="WeathertopSettings.MaxRetryAfterSeconds"/>, and turns every failure into a
    /// <see cref="PricingProviderException"/> whose <see cref="PricingProviderException.Code"/> is the service's
    /// problem code (for example <c>unknown_provider</c>) or one of <c>malformed</c>, <c>network</c>, <c>timeout</c>,
    /// <c>rate_limited</c>, and <c>http_error</c>.
    /// <para>Thread safety: safe for concurrent use.</para>
    /// </summary>
    public sealed class WeathertopClient
    {
        #region Private-Members

        private static readonly HttpClient _SharedHttp = CreateHttp();
        private readonly HttpClient _Http;
        private readonly WeathertopSettings _Settings;
        private Func<TimeSpan, CancellationToken, Task> _Delay = (TimeSpan wait, CancellationToken token) => Task.Delay(wait, token);
        private int _MaxAttempts = 3;

        #endregion

        #region Public-Members

        /// <summary>
        /// How the client waits before retrying a <c>429</c>. Defaults to <see cref="Task.Delay(TimeSpan, CancellationToken)"/>;
        /// tests substitute an instant delay. Null restores the default.
        /// </summary>
        public Func<TimeSpan, CancellationToken, Task> Delay
        {
            get => _Delay;
            set => _Delay = value ?? ((TimeSpan wait, CancellationToken token) => Task.Delay(wait, token));
        }

        /// <summary>The most attempts per request, counting the first. Clamped to 1 through 10. Defaults to 3.</summary>
        public int MaxAttempts
        {
            get => _MaxAttempts;
            set => _MaxAttempts = Math.Clamp(value, 1, 10);
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopClient"/> class.
        /// </summary>
        /// <param name="settings">The Weathertop settings (base URL, timeout, retry cap).</param>
        /// <param name="http">The HTTP client to use, or null for a shared one.</param>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        public WeathertopClient(WeathertopSettings settings, HttpClient? http = null)
        {
            _Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _Http = http ?? _SharedHttp;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// <c>GET</c> a path and parse the JSON answer.
        /// </summary>
        /// <typeparam name="T">The answer type.</typeparam>
        /// <param name="pathAndQuery">The path and query, for example <c>/v1/rates?provider=openai</c>.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The parsed answer. Never null.</returns>
        /// <exception cref="ArgumentException"><paramref name="pathAndQuery"/> is blank.</exception>
        /// <exception cref="PricingProviderException">The request failed or the answer did not parse.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<T> GetAsync<T>(string pathAndQuery, CancellationToken token) where T : class
        {
            if (String.IsNullOrWhiteSpace(pathAndQuery)) throw new ArgumentException("A path is required.", nameof(pathAndQuery));
            return SendAsync<T>(() => new HttpRequestMessage(HttpMethod.Get, Url(pathAndQuery)), token);
        }

        /// <summary>
        /// <c>POST</c> a JSON body to a path and parse the JSON answer.
        /// </summary>
        /// <typeparam name="TBody">The body type.</typeparam>
        /// <typeparam name="T">The answer type.</typeparam>
        /// <param name="path">The path, for example <c>/v1/estimates</c>.</param>
        /// <param name="body">The body.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The parsed answer. Never null.</returns>
        /// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="body"/> is null.</exception>
        /// <exception cref="PricingProviderException">The request failed or the answer did not parse.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task<T> PostAsync<TBody, T>(string path, TBody body, CancellationToken token) where T : class
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A path is required.", nameof(path));
            if (body == null) throw new ArgumentNullException(nameof(body));
            string json = JsonSerializer.Serialize(body);
            return SendAsync<T>(() =>
            {
                HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, Url(path));
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                return request;
            }, token);
        }

        /// <summary>
        /// Parse a <c>Retry-After</c> header value: delta seconds or an HTTP date.
        /// </summary>
        /// <param name="value">The header value. Null or unparseable means none.</param>
        /// <param name="nowUtc">The current time, for HTTP dates.</param>
        /// <returns>The wait, at least zero, or null when there is none.</returns>
        public static TimeSpan? ParseRetryAfter(string? value, DateTime nowUtc)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            string trimmed = value.Trim();
            if (Int64.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds))
            {
                return TimeSpan.FromSeconds(Math.Min(seconds, 86400));
            }

            if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset at))
            {
                TimeSpan wait = at.UtcDateTime - nowUtc;
                return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
            }

            return null;
        }

        #endregion

        #region Private-Methods

        private static HttpClient CreateHttp()
        {
            HttpClient http = new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("mux", Defaults.ProductVersion));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return http;
        }

        private string Url(string pathAndQuery)
        {
            return _Settings.BaseUrl + (pathAndQuery.StartsWith("/", StringComparison.Ordinal) ? pathAndQuery : "/" + pathAndQuery);
        }

        private async Task<T> SendAsync<T>(Func<HttpRequestMessage> build, CancellationToken token) where T : class
        {
            for (int attempt = 1; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(_Settings.TimeoutSeconds));
                using HttpRequestMessage request = build();
                HttpResponseMessage response;
                string text;
                try
                {
                    response = await _Http.SendAsync(request, timeout.Token).ConfigureAwait(false);
                    text = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    throw new PricingProviderException("timeout", "Weathertop at " + _Settings.BaseUrl + " did not answer within " + _Settings.TimeoutSeconds + " seconds.");
                }
                catch (HttpRequestException ex)
                {
                    throw new PricingProviderException("network", "Could not reach Weathertop at " + _Settings.BaseUrl + ": " + ex.Message, null, ex);
                }

                using (response)
                {
                    int status = (int)response.StatusCode;
                    if (response.StatusCode == (HttpStatusCode)429)
                    {
                        string? header = response.Headers.TryGetValues("Retry-After", out System.Collections.Generic.IEnumerable<string>? values) ? String.Join(",", values) : null;
                        TimeSpan wait = ParseRetryAfter(header, DateTime.UtcNow) ?? TimeSpan.FromSeconds(1);
                        if (attempt >= _MaxAttempts || wait > TimeSpan.FromSeconds(_Settings.MaxRetryAfterSeconds))
                        {
                            throw new PricingProviderException("rate_limited", "Weathertop rate-limited the request; retry after " + (int)Math.Ceiling(wait.TotalSeconds) + " seconds.", status);
                        }

                        await _Delay(wait, token).ConfigureAwait(false);
                        continue;
                    }

                    if (status < 200 || status > 299)
                    {
                        throw Problem(status, text);
                    }

                    try
                    {
                        T? parsed = JsonSerializer.Deserialize<T>(text);
                        if (parsed == null) throw new PricingProviderException("malformed", "Weathertop answered " + request.RequestUri + " with an empty body.", status);
                        return parsed;
                    }
                    catch (JsonException ex)
                    {
                        throw new PricingProviderException("malformed", "Weathertop's answer to " + request.RequestUri + " is not valid JSON: " + ex.Message, status, ex);
                    }
                }
            }
        }

        private PricingProviderException Problem(int status, string text)
        {
            try
            {
                WeathertopProblem? problem = JsonSerializer.Deserialize<WeathertopProblem>(text);
                if (problem != null && !String.IsNullOrWhiteSpace(problem.Code))
                {
                    string detail = String.IsNullOrWhiteSpace(problem.Detail) ? (problem.Title ?? String.Empty) : problem.Detail;
                    return new PricingProviderException(problem.Code, "Weathertop answered " + status + " " + problem.Code + ": " + detail, status);
                }
            }
            catch (JsonException)
            {
                // Not a problem body; fall through to the generic error.
            }

            return new PricingProviderException("http_error", "Weathertop at " + _Settings.BaseUrl + " answered HTTP " + status + ".", status);
        }

        #endregion
    }
}
