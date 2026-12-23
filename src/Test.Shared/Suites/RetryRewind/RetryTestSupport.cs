namespace Test.Shared.Suites.RetryRewind
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Net;
    using System.Net.Http;
    using System.Net.Sockets;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Runs;
    using Mux.Core.Sessions;
    using Mux.Server;

    /// <summary>
    /// Shared helpers for the retry and rewind cases: conversations, throwaway git repositories, session stores, and an
    /// in-process server on a loopback port.
    /// </summary>
    public static class RetryTestSupport
    {
        #region Public-Members

        /// <summary>The API key the test server uses.</summary>
        public const string ApiKey = "retrykey123";

        #endregion

        #region Public-Methods

        /// <summary>A user message (a typed prompt unless <paramref name="origin"/> is set).</summary>
        /// <param name="content">The text.</param>
        /// <param name="origin">The origin, or null.</param>
        /// <returns>The message.</returns>
        public static ConversationMessage User(string content, string? origin = null)
        {
            return new ConversationMessage { Role = RoleEnum.User, Content = content, Origin = origin };
        }

        /// <summary>An assistant message.</summary>
        /// <param name="content">The text.</param>
        /// <returns>The message.</returns>
        public static ConversationMessage Assistant(string content)
        {
            return new ConversationMessage { Role = RoleEnum.Assistant, Content = content };
        }

        /// <summary>A tool result message.</summary>
        /// <param name="callId">The tool call id.</param>
        /// <param name="content">The result.</param>
        /// <returns>The message.</returns>
        public static ConversationMessage Tool(string callId, string content)
        {
            return new ConversationMessage { Role = RoleEnum.Tool, ToolCallId = callId, Content = content };
        }

        /// <summary>An assistant message asking for one tool call.</summary>
        /// <param name="callId">The tool call id.</param>
        /// <returns>The message.</returns>
        public static ConversationMessage ToolCallRequest(string callId)
        {
            return new ConversationMessage { Role = RoleEnum.Assistant, Content = string.Empty, ToolCalls = new List<ToolCall> { new ToolCall { Id = callId, Name = "write_file", Arguments = "{}" } } };
        }

        /// <summary>Two plain turns: "one"/"a1", "two"/"a2".</summary>
        /// <returns>A new four-message conversation.</returns>
        public static List<ConversationMessage> TwoTurns()
        {
            return new List<ConversationMessage> { User("one"), Assistant("a1"), User("two"), Assistant("a2") };
        }

        /// <summary>The contents of a conversation as "role:content" lines, for comparisons.</summary>
        /// <param name="conversation">The conversation.</param>
        /// <returns>The joined text.</returns>
        public static string Describe(IEnumerable<ConversationMessage> conversation)
        {
            List<string> parts = new List<string>();
            foreach (ConversationMessage message in conversation)
            {
                parts.Add(message.Role.ToString().ToLowerInvariant() + ":" + (message.Content ?? string.Empty) + (string.IsNullOrEmpty(message.Origin) ? string.Empty : "@" + message.Origin));
            }

            return string.Join("|", parts);
        }

        /// <summary>True when git can run here.</summary>
        /// <returns>Whether git is available.</returns>
        public static bool GitAvailable()
        {
            try
            {
                using Process process = StartGit(Directory.GetCurrentDirectory(), new[] { "--version" });
                process.WaitForExit(5000);
                return process.ExitCode == 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Runs git in a directory and throws on failure.</summary>
        /// <param name="dir">The directory.</param>
        /// <param name="args">The arguments.</param>
        /// <exception cref="InvalidOperationException">git failed.</exception>
        public static void Git(string dir, params string[] args)
        {
            using Process process = StartGit(dir, args);
            process.WaitForExit(15000);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException("git " + string.Join(' ', args) + " failed: " + process.StandardError.ReadToEnd());
            }
        }

        /// <summary>
        /// Runs a body in a fresh temp directory, as a git repository with one commit of <c>work.txt</c> ("start") when
        /// <paramref name="git"/> is true. A missing git passes trivially, as the checkpoint suite does.
        /// </summary>
        /// <param name="git">Whether to make it a repository.</param>
        /// <param name="body">The body.</param>
        /// <returns>A task.</returns>
        public static async Task InDirectoryAsync(bool git, Func<string, Task> body)
        {
            if (git && !GitAvailable()) return;
            string dir = Path.Combine(Path.GetTempPath(), "mux_retry_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                if (git)
                {
                    Git(dir, "init");
                    Git(dir, "config", "user.email", "test@example.com");
                    Git(dir, "config", "user.name", "test");
                    Git(dir, "config", "commit.gpgsign", "false");
                    File.WriteAllText(Path.Combine(dir, "work.txt"), "start");
                    Git(dir, "add", "-A");
                    Git(dir, "commit", "-m", "init");
                }

                await body(dir).ConfigureAwait(false);
            }
            finally
            {
                TryDelete(dir);
            }
        }

        /// <summary>Reads <c>work.txt</c> in a directory.</summary>
        /// <param name="dir">The directory.</param>
        /// <returns>The content.</returns>
        public static string Work(string dir)
        {
            return File.ReadAllText(Path.Combine(dir, "work.txt"));
        }

        /// <summary>Writes <c>work.txt</c> in a directory.</summary>
        /// <param name="dir">The directory.</param>
        /// <param name="content">The content.</param>
        public static void SetWork(string dir, string content)
        {
            File.WriteAllText(Path.Combine(dir, "work.txt"), content);
        }

        /// <summary>Saves a session with a conversation into a store.</summary>
        /// <param name="store">The store.</param>
        /// <param name="id">The session id.</param>
        /// <param name="conversation">The conversation.</param>
        /// <param name="workingDirectory">The working directory, or empty.</param>
        /// <returns>A task.</returns>
        public static Task SaveSessionAsync(SessionStore store, string id, List<ConversationMessage> conversation, string workingDirectory)
        {
            return store.SaveAsync(new SessionSnapshot
            {
                Id = id,
                Title = "Retry test",
                TitlePinned = true,
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5),
                UpdatedUtc = DateTime.UtcNow.AddMinutes(-5),
                EndpointName = "ep",
                Model = "model",
                WorkingDirectory = workingDirectory,
                Labels = new List<string> { "keep-me" },
                CompactionCount = 3,
                ConversationHistory = conversation
            }, CancellationToken.None);
        }

        /// <summary>
        /// Starts a server on a loopback port with its own config directory and session store, and runs a body with the
        /// base URL, an HTTP client carrying the key, the store, and the run registry.
        /// </summary>
        /// <param name="body">The body.</param>
        /// <returns>A task.</returns>
        public static async Task WithServerAsync(Func<string, HttpClient, SessionStore, RunRegistry, Task> body)
        {
            string temp = Path.Combine(Path.GetTempPath(), "mux-retry-srv-" + Guid.NewGuid().ToString("N"));
            string config = Path.Combine(temp, "config");
            Directory.CreateDirectory(config);
            string? originalConfigDir = Environment.GetEnvironmentVariable("MUX_CONFIG_DIR");
            Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", config);
            RestServerSettings rest = new RestServerSettings { Hostname = "127.0.0.1", ApiKey = ApiKey };
            List<EndpointConfig> endpoints = new List<EndpointConfig>();
            SessionStore store = new SessionStore(Path.Combine(temp, "sessions"));
            RunRegistry runs = new RunRegistry();
            MuxServer? server = null;
            int port = 0;
            try
            {
                for (int attempt = 0; attempt < 10 && server == null; attempt++)
                {
                    port = FreeLoopbackPort();
                    rest.Port = port;
                    MuxServer candidate = new MuxServer(rest, "9.9.9-test", store, () => endpoints, null, null, null, false, runs);
                    try { candidate.Start(); server = candidate; }
                    catch (Exception) { candidate.Dispose(); Thread.Sleep(50); }
                }

                MuxAssert.IsNotNull(server, "server bound to a loopback port");
                string baseUrl = "http://127.0.0.1:" + port;
                using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ApiKey);
                for (int i = 0; i < 30; i++)
                {
                    try { await http.GetAsync(baseUrl + "/v3.0/api/health").ConfigureAwait(false); break; }
                    catch (HttpRequestException) { await Task.Delay(100).ConfigureAwait(false); }
                }

                await body(baseUrl, http, store, runs).ConfigureAwait(false);
            }
            finally
            {
                server?.Stop();
                server?.Dispose();
                Environment.SetEnvironmentVariable("MUX_CONFIG_DIR", originalConfigDir);
                TryDelete(temp);
            }
        }

        /// <summary>Waits until a condition holds, up to fifteen seconds.</summary>
        /// <param name="condition">The condition.</param>
        /// <param name="label">What is awaited, for the failure message.</param>
        /// <returns>A task.</returns>
        public static async Task WaitUntilAsync(Func<bool> condition, string label)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(15);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Timed out waiting for: " + label);
                await Task.Delay(10).ConfigureAwait(false);
            }
        }

        /// <summary>Deletes a directory tree, ignoring failures.</summary>
        /// <param name="dir">The directory.</param>
        public static void TryDelete(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        #endregion

        #region Private-Methods

        private static Process StartGit(string dir, string[] args)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = "git",
                WorkingDirectory = dir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            foreach (string arg in args) startInfo.ArgumentList.Add(arg);
            Process process = new Process { StartInfo = startInfo };
            process.Start();
            return process;
        }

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
