namespace Test.Shared.Support
{
    using System;
    using System.IO;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.McpImport;
    using Mux.Server.Routes;
    using Test.Shared.Llm;

    /// <summary>
    /// What a route contract fixture builds its call with: an <see cref="EndpointTestHub"/>, a scratch git workspace
    /// every working-directory route is pointed at (never the server's current directory), a loopback model server
    /// for the routes that reach a provider, and a loopback Mux Cloud stand-in, plus helpers that create the records a
    /// call addresses.
    /// <para>Thread safety: not thread safe; one case owns one context.</para>
    /// </summary>
    public sealed class RouteContractContext : IDisposable
    {
        #region Private-Members

        private readonly LocalLlmTestServer _Llm;
        private readonly Func<string?, McpImportEnvironment> _PreviousImportEnvironment;
        private FakeCloudServer? _Cloud;
        private int _Counter;
        private bool _Disposed;

        #endregion

        #region Public-Members

        /// <summary>The hub the calls go to.</summary>
        public EndpointTestHub Hub { get; }

        /// <summary>A scratch directory with a committed file; a git repository when git is installed.</summary>
        public string Workspace { get; }

        /// <summary>True when <see cref="Workspace"/> is a git repository.</summary>
        public bool WorkspaceIsGit { get; }

        /// <summary>The loopback OpenAI-compatible model server base URL, ending in <c>/v1</c>.</summary>
        public string ModelBaseUrl
        {
            get { return _Llm.Endpoint + "/v1"; }
        }

        /// <summary>The loopback Mux Cloud stand-in, started on first use.</summary>
        public FakeCloudServer Cloud
        {
            get { return _Cloud ??= new FakeCloudServer(); }
        }

        /// <summary>The <c>workingDirectory</c> query pair for <see cref="Workspace"/>.</summary>
        public string WorkspaceQuery
        {
            get { return "workingDirectory=" + Uri.EscapeDataString(Workspace); }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Start the hub, the model server, and the workspace.
        /// </summary>
        public RouteContractContext()
        {
            Hub = new EndpointTestHub(true);
            _Llm = LocalLlmTestServer.Start();
            Workspace = Path.Combine(Path.GetTempPath(), "mux_contract_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Workspace);

            // The MCP import routes read other tools' configuration; point them at an empty fake home so the contract
            // run never reads the real configuration of the machine running the tests.
            string importHome = Path.Combine(Workspace, ".import-home");
            Directory.CreateDirectory(importHome);
            _PreviousImportEnvironment = McpImportRoutes.EnvironmentFactory;
            McpImportRoutes.EnvironmentFactory = (string? project) => new McpImportEnvironment(McpImportPlatformEnum.Linux, importHome, null, null, project);
            if (GitFixture.IsAvailable())
            {
                GitFixture git = new GitFixture(Workspace);
                git.Write("README.md", "# contract\n\nA scratch workspace.\n").Commit("initial");
                WorkspaceIsGit = true;
            }
            else
            {
                File.WriteAllText(Path.Combine(Workspace, "README.md"), "# contract\n\nA scratch workspace.\n");
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// A name unique within this context.
        /// </summary>
        /// <param name="prefix">Prefix, for example <c>prompt</c>.</param>
        /// <returns>The name, for example <c>prompt-3</c>.</returns>
        public string Unique(string prefix)
        {
            return prefix + "-" + Interlocked.Increment(ref _Counter);
        }

        /// <summary>
        /// A JSON string literal for a value.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The quoted, escaped literal.</returns>
        public static string Quote(string value)
        {
            return JsonSerializer.Serialize(value);
        }

        /// <summary>
        /// Send a request that must succeed and return its parsed body.
        /// </summary>
        /// <param name="method">Method.</param>
        /// <param name="path">Path below the API root, with any query.</param>
        /// <param name="json">Body, or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The body's root element, detached from its document.</returns>
        /// <exception cref="AssertionFailedException">The call failed.</exception>
        public async Task<JsonElement> SendAsync(HttpMethod method, string path, string? json, CancellationToken token)
        {
            string body = await Hub.SendAsync(method, path, json, token).ConfigureAwait(false);
            using JsonDocument document = JsonDocument.Parse(String.IsNullOrWhiteSpace(body) ? "{}" : body);
            return document.RootElement.Clone();
        }

        /// <summary>
        /// Create a record and return its <c>id</c>.
        /// </summary>
        /// <param name="collection">The collection path, for example <c>/prompts</c>.</param>
        /// <param name="json">The create body.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The new record's id.</returns>
        /// <exception cref="AssertionFailedException">The create failed.</exception>
        public async Task<string> CreateAsync(string collection, string json, CancellationToken token)
        {
            JsonElement created = await SendAsync(HttpMethod.Post, collection, json, token).ConfigureAwait(false);
            return created.GetProperty("id").GetString() ?? throw new AssertionFailedException(collection + " created a record without an id");
        }

        /// <summary>
        /// Create an OpenAI-compatible endpoint that points at the loopback model server.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoint id.</returns>
        public Task<string> EndpointAsync(CancellationToken token)
        {
            string body = "{\"name\":" + Quote(Unique("contract-ep")) + ",\"adapterType\":\"openai\",\"baseUrl\":" + Quote(ModelBaseUrl) + ",\"model\":\"gpt-4o\",\"apiKey\":\"sk-contract\"}";
            return CreateAsync("/endpoints", body, token);
        }

        /// <summary>
        /// The name of an endpoint created by <see cref="EndpointAsync"/>.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The endpoint name.</returns>
        public async Task<string> EndpointNameAsync(CancellationToken token)
        {
            string id = await EndpointAsync(token).ConfigureAwait(false);
            JsonElement endpoint = await SendAsync(HttpMethod.Get, "/endpoints/" + Uri.EscapeDataString(id), null, token).ConfigureAwait(false);
            return endpoint.GetProperty("name").GetString() ?? String.Empty;
        }

        /// <summary>
        /// Create a two-message session on a loopback endpoint.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The session id.</returns>
        public async Task<string> SessionAsync(CancellationToken token)
        {
            string endpoint = await EndpointNameAsync(token).ConfigureAwait(false);
            string body = "{\"title\":\"contract\",\"endpointName\":" + Quote(endpoint) + ",\"model\":\"gpt-4o\",\"workingDirectory\":" + Quote(Workspace)
                + ",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"},{\"role\":\"assistant\",\"content\":\"hi there\"}]}";
            return await CreateAsync("/sessions", body, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Stop everything and delete the workspace.
        /// </summary>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            McpImportRoutes.EnvironmentFactory = _PreviousImportEnvironment;
            Hub.Dispose();
            _Llm.Dispose();
            _Cloud?.Dispose();
            try
            {
                if (Directory.Exists(Workspace)) Directory.Delete(Workspace, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        #endregion
    }
}
