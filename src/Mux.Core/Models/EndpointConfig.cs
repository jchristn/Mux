namespace Mux.Core.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using Mux.Core.Enums;

    /// <summary>
    /// Defines a single LLM endpoint configuration.
    /// </summary>
    public class EndpointConfig
    {
        #region Private-Members

        private int? _ToolAutoApproveSeconds = null;

        private string _Name = string.Empty;
        private AdapterTypeEnum _AdapterType = AdapterTypeEnum.Ollama;
        private string _BaseUrl = string.Empty;
        private string _Model = string.Empty;
        private bool _IsDefault = false;
        private int _MaxTokens = DefaultMaxTokens;
        private double _Temperature = DefaultTemperature;
        private int _ContextWindow = DefaultContextWindow;
        private string _ContextWindowSource = ContextWindowSourceDefault;

        /// <summary>The maximum output tokens of an endpoint that does not set <see cref="MaxTokens"/>: 8192.</summary>
        public const int DefaultMaxTokens = 8192;

        /// <summary>
        /// The context window of an endpoint that does not set <see cref="ContextWindow"/>: 32768, larger than
        /// <see cref="DefaultMaxTokens"/> so a default endpoint leaves room for input.
        /// </summary>
        public const int DefaultContextWindow = 32768;

        /// <summary>The sampling temperature of an endpoint that does not set <see cref="Temperature"/>: 0.1.</summary>
        public const double DefaultTemperature = 0.1;

        /// <summary>The request timeout of an endpoint that does not set <see cref="TimeoutMs"/>: 120000 (2 minutes).</summary>
        public const int DefaultTimeoutMs = 120000;

        /// <summary><see cref="ContextWindowSource"/> value when the endpoint configuration sets the context window.</summary>
        public const string ContextWindowSourceEndpoint = "endpoint";

        /// <summary><see cref="ContextWindowSource"/> value when a CLI override sets the context window.</summary>
        public const string ContextWindowSourceCli = "cli";

        /// <summary><see cref="ContextWindowSource"/> value when the built-in default applies.</summary>
        public const string ContextWindowSourceDefault = "default";
        private int _TimeoutMs = DefaultTimeoutMs;
        private Dictionary<string, string> _Headers = new Dictionary<string, string>();
        private bool _AutoApproveTools = false;
        private int? _MaxAgentIterations = null;
        private BackendQuirks? _Quirks = null;
        private ReasoningEffortConfig? _ReasoningEffort = null;
        private bool _ShowThinking = false;
        private string? _ApiKey = null;
        private string? _Region = null;
        private string? _Project = null;
        private string? _ApiVersion = null;
        private AuthPlacementEnum _AuthPlacement = AuthPlacementEnum.Bearer;
        private string? _AuthParameterName = null;
        private string? _Id = null;
        private bool _SyncExclude = false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="EndpointConfig"/> class with default values.
        /// </summary>
        public EndpointConfig()
        {
        }

        #endregion

        #region Public-Members

        /// <summary>
        /// Stable identifier of this endpoint: a k-sortable PrettyId with the <c>ep_</c> prefix. Null until the
        /// endpoint store first saves the endpoint, which mints one; a rename keeps it. A blank value is stored as
        /// null.
        /// </summary>
        [JsonPropertyName("id")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Id
        {
            get => _Id;
            set => _Id = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// Whether this endpoint stays on this machine only and is never synchronized through Mux Cloud. Defaults to
        /// false. Written only when true.
        /// </summary>
        [JsonPropertyName("syncExclude")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool SyncExclude
        {
            get => _SyncExclude;
            set => _SyncExclude = value;
        }

        /// <summary>
        /// JSON properties this version of mux does not know, kept as read so a save never drops a field written by
        /// a newer version. Null when there are none.
        /// </summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtensionData { get; set; }

        /// <summary>Interactive tool approval countdown in seconds. Zero disables timed approval. Null inherits the global setting. Negative values are clamped to zero.</summary>
        [JsonPropertyName("toolAutoApproveSeconds")]
        public int? ToolAutoApproveSeconds
        {
            get => _ToolAutoApproveSeconds;
            set => _ToolAutoApproveSeconds = value.HasValue ? Math.Max(0, value.Value) : null;
        }

        /// <summary>
        /// The unique name of this endpoint.
        /// </summary>
        [JsonPropertyName("name")]
        public string Name
        {
            get => _Name;
            set => _Name = value ?? throw new ArgumentNullException(nameof(Name));
        }

        /// <summary>
        /// The adapter type used to communicate with this endpoint.
        /// </summary>
        [JsonPropertyName("adapterType")]
        public AdapterTypeEnum AdapterType
        {
            get => _AdapterType;
            set => _AdapterType = value;
        }

        /// <summary>
        /// The base URL of the endpoint API.
        /// </summary>
        [JsonPropertyName("baseUrl")]
        public string BaseUrl
        {
            get => _BaseUrl;
            set => _BaseUrl = value ?? throw new ArgumentNullException(nameof(BaseUrl));
        }

        /// <summary>
        /// The model identifier to use at this endpoint.
        /// </summary>
        [JsonPropertyName("model")]
        public string Model
        {
            get => _Model;
            set => _Model = value ?? throw new ArgumentNullException(nameof(Model));
        }

        /// <summary>
        /// Whether this endpoint is the default endpoint.
        /// </summary>
        [JsonPropertyName("isDefault")]
        public bool IsDefault
        {
            get => _IsDefault;
            set => _IsDefault = value;
        }

        /// <summary>
        /// The maximum number of tokens the model may generate per response.
        /// Clamped to the range 1024-131072.
        /// </summary>
        [JsonPropertyName("maxTokens")]
        public int MaxTokens
        {
            get => _MaxTokens;
            set => _MaxTokens = Math.Clamp(value, 1024, 131072);
        }

        /// <summary>
        /// The sampling temperature for generation.
        /// Clamped to the range 0.0-2.0.
        /// </summary>
        [JsonPropertyName("temperature")]
        public double Temperature
        {
            get => _Temperature;
            set => _Temperature = Math.Clamp(value, 0.0, 2.0);
        }

        /// <summary>
        /// The total context window size in tokens.
        /// Clamped to the range 1024-1048576.
        /// </summary>
        [JsonPropertyName("contextWindow")]
        public int ContextWindow
        {
            get => _ContextWindow;
            set
            {
                _ContextWindow = Math.Clamp(value, 1024, 1048576);
                _ContextWindowSource = ContextWindowSourceEndpoint;
            }
        }

        /// <summary>
        /// Where <see cref="ContextWindow"/> came from: <c>endpoint</c> when the endpoint configuration sets
        /// it, <c>cli</c> when a <c>--context-window</c> override set it, or <c>default</c> when neither did
        /// and the built-in 32768 applies. Setting <see cref="ContextWindow"/> marks it <c>endpoint</c>.
        /// Not persisted.
        /// </summary>
        [JsonIgnore]
        public string ContextWindowSource
        {
            get => _ContextWindowSource;
            set => _ContextWindowSource = string.IsNullOrWhiteSpace(value) ? ContextWindowSourceDefault : value;
        }

        /// <summary>
        /// The HTTP request timeout in milliseconds for bounded requests.
        /// Clamped to a minimum of 10000 (10 seconds). Defaults to 120000 (2 minutes).
        /// Streaming chat responses may exceed this value and are cancelled by the caller instead.
        /// </summary>
        [JsonPropertyName("timeoutMs")]
        public int TimeoutMs
        {
            get => _TimeoutMs;
            set => _TimeoutMs = Math.Max(value, 10000);
        }

        /// <summary>
        /// Custom HTTP headers to include in every request to this endpoint.
        /// Common use: authentication headers like Authorization or x-api-key.
        /// </summary>
        [JsonPropertyName("headers")]
        public Dictionary<string, string> Headers
        {
            get => _Headers;
            set => _Headers = value ?? new Dictionary<string, string>();
        }

        /// <summary>
        /// Whether tool calls should be auto-approved when this endpoint is active.
        /// </summary>
        [JsonPropertyName("autoApproveTools")]
        public bool AutoApproveTools
        {
            get => _AutoApproveTools;
            set => _AutoApproveTools = value;
        }

        /// <summary>
        /// Optional endpoint-scoped maximum number of agent loop iterations before forcing a stop.
        /// When null, the global <see cref="MuxSettings.MaxAgentIterations"/> value is used.
        /// Clamped to the range 1-1024 when set.
        /// </summary>
        [JsonPropertyName("maxAgentIterations")]
        public int? MaxAgentIterations
        {
            get => _MaxAgentIterations;
            set => _MaxAgentIterations = value.HasValue
                ? Math.Clamp(value.Value, 1, 1024)
                : null;
        }

        /// <summary>
        /// Optional backend-specific behavioral overrides.
        /// </summary>
        [JsonPropertyName("quirks")]
        public BackendQuirks? Quirks
        {
            get => _Quirks;
            set => _Quirks = value;
        }

        /// <summary>
        /// Optional reasoning effort selection for this endpoint. When null (the default), no reasoning
        /// field is sent and requests are unchanged. A selected level drives provider-appropriate defaults.
        /// </summary>
        [JsonPropertyName("reasoningEffort")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ReasoningEffortConfig? ReasoningEffort
        {
            get => _ReasoningEffort;
            set => _ReasoningEffort = value;
        }

        /// <summary>
        /// Whether the model's reasoning ("thinking") is captured and displayed when this endpoint is
        /// active. Defaults to false. When false, no reasoning is surfaced and behavior is unchanged.
        /// </summary>
        [JsonPropertyName("showThinking")]
        public bool ShowThinking
        {
            get => _ShowThinking;
            set => _ShowThinking = value;
        }

        /// <summary>
        /// Optional API key for adapters that authenticate with a key passed to the client rather than a raw
        /// header: <c>anthropic</c> (<c>x-api-key</c>), <c>gemini</c> (URL key), and <c>azure-openai</c>
        /// (<c>api-key</c> header). Accepts a literal value or a <c>${VAR}</c> environment reference. The
        /// OpenAI-family adapters continue to authenticate via <see cref="Headers"/>. Ignored by adapters that
        /// resolve credentials from the environment (<c>vertex</c>, <c>bedrock</c>).
        /// </summary>
        [JsonPropertyName("apiKey")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ApiKey
        {
            get => _ApiKey;
            set => _ApiKey = value;
        }

        /// <summary>
        /// Cloud region for adapters that require one: <c>vertex</c> (e.g. <c>us-central1</c>) and
        /// <c>bedrock</c> (e.g. <c>us-east-1</c>). Accepts a literal value or a <c>${VAR}</c> reference.
        /// </summary>
        [JsonPropertyName("region")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Region
        {
            get => _Region;
            set => _Region = value;
        }

        /// <summary>
        /// Google Cloud project id, required by the <c>vertex</c> adapter. Accepts a literal value or a
        /// <c>${VAR}</c> reference.
        /// </summary>
        [JsonPropertyName("project")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Project
        {
            get => _Project;
            set => _Project = value;
        }

        /// <summary>
        /// Optional Azure OpenAI <c>api-version</c> for the <c>azure-openai</c> adapter. When null, PolyPrompt's
        /// default API version is used.
        /// </summary>
        [JsonPropertyName("apiVersion")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ApiVersion
        {
            get => _ApiVersion;
            set => _ApiVersion = value;
        }

        /// <summary>
        /// How <see cref="ApiKey"/> is presented to the service for the OpenAI-family HTTP adapters
        /// (<c>openai</c>, <c>openai-compatible</c>, <c>vllm</c>, <c>ollama</c>): as an
        /// <c>Authorization: Bearer</c> header (the default), as a caller-named header, or as a caller-named
        /// query-string parameter. This is required for services that authenticate with a query-string value
        /// or a custom header rather than a bearer token. Native adapters (<c>anthropic</c>, <c>gemini</c>,
        /// <c>azure-openai</c>, <c>vertex</c>, <c>bedrock</c>, <c>ollama-cloud</c>, <c>xai</c>) carry a fixed scheme and ignore this.
        /// </summary>
        [JsonPropertyName("authPlacement")]
        public AuthPlacementEnum AuthPlacement
        {
            get => _AuthPlacement;
            set => _AuthPlacement = value;
        }

        /// <summary>
        /// The header name (for <see cref="AuthPlacementEnum.Header"/>) or query-string parameter name (for
        /// <see cref="AuthPlacementEnum.Query"/>) that carries <see cref="ApiKey"/>. Ignored when
        /// <see cref="AuthPlacement"/> is <see cref="AuthPlacementEnum.Bearer"/>. Common values: <c>x-api-key</c>,
        /// <c>api-key</c>, or <c>key</c>.
        /// </summary>
        [JsonPropertyName("authParameterName")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AuthParameterName
        {
            get => _AuthParameterName;
            set => _AuthParameterName = value;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Creates a deep copy of this endpoint, including nested settings (headers, quirks, reasoning effort, and
        /// unknown properties), via a JSON round trip so no field is missed as new ones are added. The one property
        /// that is not persisted, <see cref="ContextWindowSource"/>, is copied directly. The copy is independent:
        /// mutating it does not affect the original. The copy keeps <see cref="Id"/>; a caller making a new endpoint
        /// from it clears the id so the store mints a new one.
        /// </summary>
        /// <returns>A deep copy of this endpoint.</returns>
        public EndpointConfig Clone()
        {
            string json = JsonSerializer.Serialize(this);
            EndpointConfig copy = JsonSerializer.Deserialize<EndpointConfig>(json) ?? new EndpointConfig();
            copy.ContextWindowSource = ContextWindowSource;
            return copy;
        }

        #endregion
    }
}
