namespace Mux.Core.Observability
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Diagnostics.Metrics;

    /// <summary>
    /// Telemetry for inbound tool calls to <c>mux mcp serve</c> (TEL-2): a counter and a duration histogram labeled by
    /// tool, transport, and outcome, and one <c>mcp_server tools/call</c> server span per call. Tool labels come from the
    /// fixed set the server registers; any other name counts as <c>other</c>. Arguments and results are never recorded.
    /// <para>Best-effort and thread safe: every member swallows its own failures and may be called concurrently.</para>
    /// </summary>
    public static class MuxMcpServerTelemetry
    {
        #region Public-Members

        /// <summary>Transport: JSON-RPC over standard input and output.</summary>
        public const string TransportStdio = "stdio";

        /// <summary>Transport: streamable HTTP.</summary>
        public const string TransportHttp = "http";

        /// <summary>
        /// The tool names counted by name: every tool <c>mux mcp serve</c> can register.
        /// </summary>
        public static IReadOnlyCollection<string> KnownTools
        {
            get => _Tools;
        }

        #endregion

        #region Private-Members

        private static readonly HashSet<string> _Tools = new HashSet<string>(StringComparer.Ordinal)
        {
            "run", "list_sessions", "get_session", "list_endpoints", "list_skills", "bash", "powershell", "run_skill"
        };

        private static readonly Counter<long> _Calls = MuxTelemetry.Meter.CreateCounter<long>(MuxTelemetryNames.McpServerCalls, "{call}", "Inbound mux mcp serve tool calls by tool, transport, and outcome.");
        private static readonly Histogram<double> _Duration = MuxTelemetry.Meter.CreateHistogram<double>(MuxTelemetryNames.McpServerCallDuration, "s", "Inbound mux mcp serve tool call duration.");

        #endregion

        #region Public-Methods

        /// <summary>
        /// The bounded label for a tool name.
        /// </summary>
        /// <param name="tool">The tool name.</param>
        /// <returns>The name when it is in <see cref="KnownTools"/>, else <c>other</c>.</returns>
        public static string ToolLabel(string? tool)
        {
            return tool != null && _Tools.Contains(tool) ? tool : "other";
        }

        /// <summary>
        /// Starts the <c>mcp_server tools/call</c> server span for one inbound call. Never throws.
        /// </summary>
        /// <param name="tool">The tool name (span attribute).</param>
        /// <param name="transport"><see cref="TransportStdio"/> or <see cref="TransportHttp"/>.</param>
        /// <returns>The span, or null when nothing is listening.</returns>
        public static Activity? StartCall(string tool, string transport)
        {
            Activity? span = MuxTelemetry.StartActivity("mcp_server tools/call", ActivityKind.Server);
            MuxTelemetry.SetTag(span, MuxTelemetryNames.AttrToolName, tool);
            MuxTelemetry.SetTag(span, MuxTelemetryNames.AttrMcpTransport, transport);
            MuxTelemetry.SetTag(span, "rpc.method", "tools/call");
            return span;
        }

        /// <summary>
        /// Records one finished inbound call. Never throws.
        /// </summary>
        /// <param name="tool">The tool name.</param>
        /// <param name="transport"><see cref="TransportStdio"/> or <see cref="TransportHttp"/>.</param>
        /// <param name="outcome">success, failure (the tool refused the call), error, or cancelled.</param>
        /// <param name="seconds">Call duration in seconds.</param>
        public static void RecordCall(string tool, string transport, string outcome, double seconds)
        {
            try
            {
                TagList tags = new TagList
                {
                    { MuxTelemetryNames.LabelTool, ToolLabel(tool) },
                    { MuxTelemetryNames.LabelTransport, transport == TransportHttp ? TransportHttp : TransportStdio },
                    { MuxTelemetryNames.LabelOutcome, MuxTelemetry.SanitizeCode(outcome) }
                };
                _Calls.Add(1, tags);
                _Duration.Record(seconds, tags);
            }
            catch (Exception)
            {
            }
        }

        #endregion
    }
}
