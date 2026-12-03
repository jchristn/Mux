namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas shared across tags (with example values).
    /// </summary>
    internal static class CommonSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["ApiError"] = Obj(new Dictionary<string, M>
            {
                ["Error"] = Pstr("Short machine-readable error code."),
                ["Message"] = Pstr("Human-readable message.")
            }, new Dictionary<string, object?> { ["Error"] = "BadRequest", ["Message"] = "'endpoint' is required." },
               new List<string> { "Error", "Message" }, "The standard error envelope returned for 4xx/5xx responses.");
        }
    }
}
