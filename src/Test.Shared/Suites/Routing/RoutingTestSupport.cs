namespace Test.Shared.Suites.Routing
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Endpoints.Routing;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Shared helpers for the routing and spend cap cases: endpoints, profiles, a mock-model run, a capturing usage
    /// recorder, and temporary directories.
    /// </summary>
    public static class RoutingTestSupport
    {
        #region Public-Members

        /// <summary>The run's own (expensive) model.</summary>
        public const string BigModel = "big-model";

        /// <summary>The cheap model rules route to.</summary>
        public const string CheapModel = "cheap-model";

        #endregion

        #region Public-Methods

        /// <summary>An endpoint named <paramref name="name"/> for <paramref name="model"/> at <paramref name="baseUrl"/>.</summary>
        /// <param name="name">The endpoint name.</param>
        /// <param name="model">The model.</param>
        /// <param name="baseUrl">The base URL.</param>
        /// <returns>The endpoint.</returns>
        public static EndpointConfig Endpoint(string name, string model, string baseUrl = "http://127.0.0.1:9")
        {
            return new EndpointConfig { Name = name, Model = model, BaseUrl = baseUrl, AdapterType = AdapterTypeEnum.OpenAiCompatible, Headers = new Dictionary<string, string>() };
        }

        /// <summary>A rule.</summary>
        /// <param name="endpoint">The target endpoint name.</param>
        /// <param name="when">The conditions, or null for a catch-all.</param>
        /// <param name="name">The optional label.</param>
        /// <returns>The rule.</returns>
        public static RoutingRule Rule(string endpoint, RoutingCondition? when = null, string? name = null)
        {
            return new RoutingRule { Endpoint = endpoint, When = when, Name = name };
        }

        /// <summary>A profile.</summary>
        /// <param name="name">The name.</param>
        /// <param name="rules">The rules in order.</param>
        /// <returns>The profile.</returns>
        public static RoutingProfile Profile(string name, params RoutingRule[] rules)
        {
            return new RoutingProfile { Name = name, Rules = new List<RoutingRule>(rules) };
        }

        /// <summary>A pricing table with the big model at $10 / $30 per million tokens and the cheap one at $1 / $2.</summary>
        /// <returns>The table.</returns>
        public static PricingTable Pricing()
        {
            PricingTable table = new PricingTable();
            table.Models[BigModel] = new ModelPricing { InputPerMTok = 10, CachedInputPerMTok = 10, OutputPerMTok = 30 };
            table.Models[CheapModel] = new ModelPricing { InputPerMTok = 1, CachedInputPerMTok = 1, OutputPerMTok = 2 };
            return table;
        }

        /// <summary>An SSE text chunk that reports <paramref name="promptTokens"/> input tokens and no output.</summary>
        /// <param name="text">The answer text.</param>
        /// <param name="promptTokens">Input tokens to report.</param>
        /// <returns>The chunk.</returns>
        public static string TextWithUsage(string text, int promptTokens)
        {
            return "{\"choices\":[{\"delta\":{\"content\":\"" + text + "\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":" + promptTokens + ",\"completion_tokens\":0,\"total_tokens\":" + promptTokens + "}}";
        }

        /// <summary>An SSE chunk that calls <c>list_directory</c> and reports <paramref name="promptTokens"/> input tokens.</summary>
        /// <param name="id">The tool call id.</param>
        /// <param name="promptTokens">Input tokens to report.</param>
        /// <returns>The chunk.</returns>
        public static string ToolCallWithUsage(string id, int promptTokens)
        {
            return "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"" + id + "\",\"function\":{\"name\":\"list_directory\",\"arguments\":\"{\\\"path\\\":\\\".\\\"}\"}}]},\"finish_reason\":\"tool_calls\"}],\"usage\":{\"prompt_tokens\":" + promptTokens + ",\"completion_tokens\":0,\"total_tokens\":" + promptTokens + "}}";
        }

        /// <summary>The <c>model</c> each recorded request named, in order.</summary>
        /// <param name="requests">The request bodies.</param>
        /// <returns>The models.</returns>
        public static List<string> ModelsCalled(IEnumerable<string> requests)
        {
            List<string> models = new List<string>();
            foreach (string body in requests)
            {
                using (System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(body))
                {
                    models.Add(doc.RootElement.TryGetProperty("model", out System.Text.Json.JsonElement m) ? m.GetString() ?? string.Empty : string.Empty);
                }
            }

            return models;
        }

        /// <summary>
        /// Runs <paramref name="body"/> with a new temporary directory that is deleted afterwards.
        /// </summary>
        /// <param name="body">The work.</param>
        /// <returns>A task.</returns>
        public static async Task WithTempAsync(Func<string, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-routing-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                await body(dir).ConfigureAwait(false);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>A runtime over fixed endpoints.</summary>
        /// <param name="profile">The profile, or null.</param>
        /// <param name="limits">The caps, or null.</param>
        /// <param name="spentToday">Earlier spend today.</param>
        /// <param name="endpoints">The configured endpoints.</param>
        /// <returns>The runtime.</returns>
        public static RoutingRuntime Runtime(RoutingProfile? profile, LimitsSettings? limits, double spentToday, params EndpointConfig[] endpoints)
        {
            return new RoutingRuntime(EndpointRouter.ForEndpoints(profile, endpoints), limits, new FixedDailySpendSource(spentToday), null, Pricing());
        }

        #endregion
    }
}
