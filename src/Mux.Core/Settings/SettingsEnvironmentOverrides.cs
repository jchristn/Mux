namespace Mux.Core.Settings
{
    using System;
    using Mux.Core.Models;

    /// <summary>
    /// Applies the <c>MUX_*</c> environment overrides to loaded settings (see <c>docs/CONFIG.md</c>). Overrides are
    /// never written back to <c>settings.json</c>, and the Mux Cloud machine credential is never read from the
    /// environment.
    /// </summary>
    internal static class SettingsEnvironmentOverrides
    {
        public static void Apply(MuxSettings settings)
        {
            // Mux Cloud overrides (see docs/CONFIG.md). The machine credential is never read from the environment.
            if (TryParseBoolean(Environment.GetEnvironmentVariable("MUX_CLOUD_ENABLED"), out bool cloudEnabled))
            {
                settings.Cloud.Enabled = cloudEnabled;
            }

            string? cloudServerUrl = Environment.GetEnvironmentVariable("MUX_CLOUD_SERVER_URL");
            if (!string.IsNullOrWhiteSpace(cloudServerUrl))
            {
                settings.Cloud.ServerUrl = cloudServerUrl;
            }

            if (TryParseBoolean(Environment.GetEnvironmentVariable("MUX_CLOUD_ALLOW_REMOTE_TOOL_APPROVAL"), out bool remoteApproval))
            {
                settings.Cloud.AllowRemoteToolApproval = remoteApproval;
            }

            string? ignoreCertErrorsValue = Environment.GetEnvironmentVariable("MUX_IGNORE_CERT_ERRORS");
            if (TryParseBoolean(ignoreCertErrorsValue, out bool ignoreCertErrors))
            {
                settings.IgnoreCertErrors = ignoreCertErrors;
            }

            string? telemetryEnabledValue = Environment.GetEnvironmentVariable("MUX_TELEMETRY_ENABLED");
            if (TryParseBoolean(telemetryEnabledValue, out bool telemetryEnabled))
            {
                settings.Telemetry.Enabled = telemetryEnabled;
            }

            // OpenTelemetry export overrides (see TELEMETRY.md). Unset variables leave settings.json untouched.
            if (TryParseBoolean(Environment.GetEnvironmentVariable("MUX_OBSERVABILITY_ENABLED"), out bool observabilityEnabled))
            {
                settings.Observability.Enabled = observabilityEnabled;
            }

            string? otlpEndpoint = Environment.GetEnvironmentVariable("MUX_OTLP_ENDPOINT");
            if (!string.IsNullOrWhiteSpace(otlpEndpoint))
            {
                settings.Observability.OtlpEndpoint = otlpEndpoint;
            }

            string? otlpProtocol = Environment.GetEnvironmentVariable("MUX_OTLP_PROTOCOL");
            if (!string.IsNullOrWhiteSpace(otlpProtocol))
            {
                settings.Observability.OtlpProtocol = otlpProtocol;
            }

            if (TryParseBoolean(Environment.GetEnvironmentVariable("MUX_PROMETHEUS_ENABLED"), out bool prometheusEnabled))
            {
                settings.Observability.PrometheusEnabled = prometheusEnabled;
            }

            string? prometheusPort = Environment.GetEnvironmentVariable("MUX_PROMETHEUS_PORT");
            if (!string.IsNullOrWhiteSpace(prometheusPort) && int.TryParse(prometheusPort, out int parsedPort))
            {
                settings.Observability.PrometheusPort = parsedPort;
            }

            string? serviceName = Environment.GetEnvironmentVariable("MUX_OTEL_SERVICE_NAME");
            if (!string.IsNullOrWhiteSpace(serviceName))
            {
                settings.Observability.ServiceName = serviceName;
            }
        }

        public static bool TryParseBoolean(string? value, out bool result)
        {
            result = false;

            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "1":
                case "true":
                case "yes":
                case "y":
                case "on":
                    result = true;
                    return true;
                case "0":
                case "false":
                case "no":
                case "n":
                case "off":
                    result = false;
                    return true;
                default:
                    return false;
            }
        }
    }
}
