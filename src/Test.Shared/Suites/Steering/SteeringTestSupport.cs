namespace Test.Shared.Suites.Steering
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Net.Http;
    using System.Net.Sockets;
    using System.Net.WebSockets;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server;

    /// <summary>
    /// Helpers for the steering cases: mock-model chunks, a temporary directory, and a running server that shares a
    /// run registry with the test.
    /// </summary>
    public static class SteeringTestSupport
    {
        #region Public-Members

        /// <summary>The API key the test server requires.</summary>
        public const string ApiKey = "steerkey123";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds a streaming chunk in which the model calls one tool.
        /// </summary>
        /// <param name="tool">The tool name.</param>
        /// <param name="id">The tool call id.</param>
        /// <param name="argumentsJson">The arguments as a JSON object string.</param>
        /// <returns>The SSE chunk body.</returns>
        public static string ToolCallChunk(string tool, string id, string argumentsJson)
        {
            string arguments = JsonSerializer.Serialize(argumentsJson);
            return "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"" + id + "\",\"function\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}}]},\"finish_reason\":\"tool_calls\"}]}";
        }

        /// <summary>
        /// Runs <paramref name="body"/> with a new temporary directory, deleted afterwards.
        /// </summary>
        /// <param name="body">The work.</param>
        /// <returns>A task that completes when the work and the cleanup are done.</returns>
        public static async Task WithTempAsync(Func<string, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-steer-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                await body(dir).ConfigureAwait(false);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        /// <summary>
        /// Starts a server on a free loopback port that shares <paramref name="runs"/>, runs <paramref name="body"/> with
        /// its base URL, and stops it.
        /// </summary>
        /// <param name="runs">The registry the server exposes.</param>
        /// <param name="body">The work, given the base URL.</param>
        /// <returns>A task that completes when the work is done and the server stopped.</returns>
        public static async Task WithServerAsync(RunRegistry runs, Func<string, Task> body)
        {
            string sessions = Path.Combine(Path.GetTempPath(), "mux-steer-sessions-" + Guid.NewGuid().ToString("N"));
            RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = ApiKey };
            List<EndpointConfig> endpoints = new List<EndpointConfig>();
            MuxServer? server = null;
            int port = 0;
            for (int attempt = 0; attempt < 10 && server == null; attempt++)
            {
                port = FreeLoopbackPort();
                rest.Port = port;
                MuxServer candidate = new MuxServer(rest, "9.9.9-test", new SessionStore(sessions), () => endpoints, null, null, null, false, runs);
                try { candidate.Start(); server = candidate; }
                catch (Exception) { candidate.Dispose(); await Task.Delay(50).ConfigureAwait(false); }
            }

            MuxAssert.IsNotNull(server, "server bound to a loopback port");
            string baseUrl = "http://127.0.0.1:" + port;
            try
            {
                using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                {
                    for (int attempt = 0; attempt < 30; attempt++)
                    {
                        try { await http.GetAsync(baseUrl + "/v3.0/api/health").ConfigureAwait(false); break; }
                        catch (Exception) { await Task.Delay(100).ConfigureAwait(false); }
                    }
                }

                await body(baseUrl).ConfigureAwait(false);
            }
            finally
            {
                server?.Stop();
                server?.Dispose();
                try { if (Directory.Exists(sessions)) Directory.Delete(sessions, true); } catch (Exception) { }
            }
        }

        /// <summary>
        /// Posts a steer request and returns the status code and body.
        /// </summary>
        /// <param name="baseUrl">The server base URL.</param>
        /// <param name="runId">The run id.</param>
        /// <param name="json">The request body, or null for none.</param>
        /// <param name="withKey">Whether to send the API key.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>The status code and body, as a <see cref="SteerHttpResult"/>.</returns>
        public static async Task<SteerHttpResult> PostSteerAsync(string baseUrl, string runId, string? json, bool withKey, CancellationToken cancellationToken)
        {
            using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/v3.0/api/runs/" + Uri.EscapeDataString(runId) + "/steer"))
            {
                if (withKey) request.Headers.Add("Authorization", "Bearer " + ApiKey);
                if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                using (HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    return new SteerHttpResult((int)response.StatusCode, body);
                }
            }
        }

        /// <summary>
        /// Sends one text frame.
        /// </summary>
        /// <param name="socket">The socket.</param>
        /// <param name="text">The frame.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>A task that completes when the frame is sent.</returns>
        public static Task SendTextAsync(ClientWebSocket socket, string text, CancellationToken cancellationToken)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            return socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken);
        }

        /// <summary>
        /// Receives one text frame, waiting at most five seconds.
        /// </summary>
        /// <param name="socket">The socket.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>The frame text.</returns>
        public static async Task<string> ReceiveTextAsync(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                byte[] buffer = new byte[8192];
                StringBuilder text = new StringBuilder();
                while (true)
                {
                    WebSocketReceiveResult result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) return text.ToString();
                    text.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                    if (result.EndOfMessage) return text.ToString();
                }
            }
        }

        /// <summary>
        /// Waits until <paramref name="condition"/> holds or two seconds pass.
        /// </summary>
        /// <param name="condition">The condition.</param>
        /// <returns>True when the condition held in time.</returns>
        public static async Task<bool> EventuallyAsync(Func<bool> condition)
        {
            for (int i = 0; i < 40; i++)
            {
                if (condition()) return true;
                await Task.Delay(50).ConfigureAwait(false);
            }

            return condition();
        }

        #endregion

        #region Private-Methods

        private static int FreeLoopbackPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        #endregion
    }
}
