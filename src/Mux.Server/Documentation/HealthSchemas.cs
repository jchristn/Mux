namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Health</c> operations.
    /// </summary>
    internal static class HealthSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["HealthResponse"] = Obj(new Dictionary<string, M>
            {
                ["Status"] = Pstr("Fixed status literal (`healthy`)."),
                ["Product"] = Pstr("Product name (`mux`)."),
                ["Version"] = Pstr("Product version."),
                ["ApiVersion"] = Pint("API version clients negotiate against: 3 for the `/v3.0` paths."),
                ["Features"] = Parr(Pstr("Feature name."), "Optional capabilities, for example `ws-tickets`, `config-records`, `endpoint-revisions`, `endpoint-export`."),
                ["Pid"] = Pint("Process id hosting the server."),
                ["StartedUtc"] = Pstr("UTC start time.", "date-time"),
                ["Uptime"] = Pstr("Uptime, formatted d.hh:mm:ss."),
                ["TimestampUtc"] = Pstr("UTC time this response was produced.", "date-time")
            }, new Dictionary<string, object?>
            {
                ["Status"] = "healthy", ["Product"] = "mux", ["Version"] = "0.11.0", ["ApiVersion"] = 3, ["Features"] = new[] { "ws-tickets", "config-records" },
                ["Pid"] = 41288, ["Uptime"] = "0.00:12:03"
            });
        }
    }
}
