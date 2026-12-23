namespace Mux.Core.Setup
{
    using System;
    using System.IO;
    using System.Net;
    using System.Net.Http;
    using System.Security.Cryptography;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Reads releases laid out the way GitHub serves them, the same layout the one-line installers use:
    /// <c>{base}/latest</c> redirects to <c>{base}/tag/v{version}</c>, and assets are at
    /// <c>{base}/download/v{version}/{name}</c>. A mirror or a test feed on <c>127.0.0.1</c> works the same way.
    /// <para>Thread safety: safe to use concurrently; it holds no state besides the client.</para>
    /// </summary>
    public class ReleaseFeed
    {
        #region Public-Members

        /// <summary>The default release base URL.</summary>
        public const string DefaultBaseUrl = "https://github.com/jchristn/Mux/releases";

        /// <summary>The release base URL, without a trailing slash. Never null.</summary>
        public string BaseUrl { get; }

        #endregion

        #region Private-Members

        private readonly HttpClient _Client;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="client">The HTTP client; it must follow redirects. Required.</param>
        /// <param name="baseUrl">The release base URL; null or blank uses <see cref="DefaultBaseUrl"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="client"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="baseUrl"/> is not an absolute http or https URL.</exception>
        public ReleaseFeed(HttpClient client, string? baseUrl)
        {
            _Client = client ?? throw new ArgumentNullException(nameof(client));
            string url = string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.Trim().TrimEnd('/');
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                throw new ArgumentException("The release base URL must be an absolute http or https URL: " + url, nameof(baseUrl));
            }

            BaseUrl = url;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The page for a release, for example <c>https://github.com/jchristn/Mux/releases/tag/v3.1.0</c>.
        /// </summary>
        /// <param name="version">The version. Required.</param>
        /// <returns>The URL.</returns>
        public string ReleasePageUrl(string version)
        {
            ArgumentNullException.ThrowIfNull(version);
            return BaseUrl + "/tag/v" + version;
        }

        /// <summary>
        /// The URL of a release asset.
        /// </summary>
        /// <param name="version">The version. Required.</param>
        /// <param name="name">The asset name. Required.</param>
        /// <returns>The URL.</returns>
        public string AssetUrl(string version, string name)
        {
            ArgumentNullException.ThrowIfNull(version);
            ArgumentNullException.ThrowIfNull(name);
            return BaseUrl + "/download/v" + version + "/" + Uri.EscapeDataString(name);
        }

        /// <summary>
        /// Find the latest release's version by following <c>{base}/latest</c> to its tag.
        /// </summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>The version, without a leading <c>v</c>.</returns>
        /// <exception cref="UpdateFeedException">The feed cannot be reached or does not name a release.</exception>
        /// <exception cref="OperationCanceledException">Canceled by <paramref name="token"/>.</exception>
        public async Task<string> ResolveLatestVersionAsync(CancellationToken token)
        {
            string url = BaseUrl + "/latest";
            using (HttpResponseMessage response = await SendAsync(url, token).ConfigureAwait(false))
            {
                string landed = response.RequestMessage?.RequestUri?.AbsolutePath ?? string.Empty;
                int tag = landed.LastIndexOf("/tag/", StringComparison.Ordinal);
                string version = tag >= 0 ? Uri.UnescapeDataString(landed.Substring(tag + 5)).TrimStart('v', 'V') : string.Empty;
                if (!ReleaseVersion.TryParse(version, out ReleaseVersion? parsed) || parsed == null)
                {
                    throw new UpdateFeedException("Could not find the latest release at " + url + " (it led to " + landed + ").");
                }

                return parsed.ToString();
            }
        }

        /// <summary>
        /// Download a small release asset into memory.
        /// </summary>
        /// <param name="version">The version. Required.</param>
        /// <param name="name">The asset name. Required.</param>
        /// <param name="maxBytes">The most bytes accepted. Must be positive.</param>
        /// <param name="token">Cancellation.</param>
        /// <returns>The bytes, or null when the asset does not exist (HTTP 404).</returns>
        /// <exception cref="UpdateFeedException">The download fails or is larger than <paramref name="maxBytes"/>.</exception>
        /// <exception cref="OperationCanceledException">Canceled by <paramref name="token"/>.</exception>
        public async Task<byte[]?> TryDownloadAsync(string version, string name, long maxBytes, CancellationToken token)
        {
            using (MemoryStream buffer = new MemoryStream())
            {
                string? hash = await TryDownloadToAsync(version, name, buffer, maxBytes, token).ConfigureAwait(false);
                return hash == null ? null : buffer.ToArray();
            }
        }

        /// <summary>
        /// Download a release asset into a stream, hashing it on the way.
        /// </summary>
        /// <param name="version">The version. Required.</param>
        /// <param name="name">The asset name. Required.</param>
        /// <param name="destination">Where the bytes go. Required.</param>
        /// <param name="maxBytes">The most bytes accepted. Must be positive.</param>
        /// <param name="token">Cancellation.</param>
        /// <returns>The lower-case hex SHA-256 of the bytes, or null when the asset does not exist (HTTP 404).</returns>
        /// <exception cref="UpdateFeedException">The download fails or is larger than <paramref name="maxBytes"/>.</exception>
        /// <exception cref="OperationCanceledException">Canceled by <paramref name="token"/>.</exception>
        public async Task<string?> TryDownloadToAsync(string version, string name, Stream destination, long maxBytes, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(destination);
            if (maxBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxBytes), "maxBytes must be positive.");
            string url = AssetUrl(version, name);
            using (HttpResponseMessage response = await SendAsync(url, token, allowNotFound: true).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                long? declared = response.Content.Headers.ContentLength;
                if (declared.HasValue && declared.Value > maxBytes) throw new UpdateFeedException(name + " is " + declared.Value + " bytes, more than the " + maxBytes + " allowed.");

                using (IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                using (Stream body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                {
                    byte[] chunk = new byte[81920];
                    long total = 0;
                    while (true)
                    {
                        int read = await body.ReadAsync(chunk.AsMemory(0, chunk.Length), token).ConfigureAwait(false);
                        if (read == 0) break;
                        total += read;
                        if (total > maxBytes) throw new UpdateFeedException(name + " is larger than the " + maxBytes + " bytes allowed.");
                        sha.AppendData(chunk, 0, read);
                        await destination.WriteAsync(chunk.AsMemory(0, read), token).ConfigureAwait(false);
                    }

                    return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                }
            }
        }

        #endregion

        #region Private-Methods

        private async Task<HttpResponseMessage> SendAsync(string url, CancellationToken token, bool allowNotFound = false)
        {
            HttpResponseMessage response;
            try
            {
                response = await _Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                throw new UpdateFeedException("Could not reach " + url + ": " + ex.Message, ex);
            }
            catch (TaskCanceledException ex) when (!token.IsCancellationRequested)
            {
                throw new UpdateFeedException("Timed out reaching " + url + ".", ex);
            }

            if (response.IsSuccessStatusCode || (allowNotFound && response.StatusCode == HttpStatusCode.NotFound)) return response;
            int status = (int)response.StatusCode;
            response.Dispose();
            throw new UpdateFeedException(url + " answered HTTP " + status + ".");
        }

        #endregion
    }
}
