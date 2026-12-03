namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Memory</c> operations.
    /// </summary>
    internal static class MemorySchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["MemoryDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("The memory's name (its slug)."),
                ["Scope"] = Pstr("`project` or `global`."),
                ["Description"] = Pstr("The one-line description shown in the prompt index."),
                ["Content"] = Pstr("The full text."),
                ["CreatedUtc"] = Pstr("When it was created (UTC)."),
                ["UpdatedUtc"] = Pstr("When it was last changed (UTC).")
            }, new Dictionary<string, object?> { ["Name"] = "test-command", ["Scope"] = "project", ["Description"] = "Run tests with dotnet test src/Mux.sln", ["Content"] = "Run tests with dotnet test src/Mux.sln", ["CreatedUtc"] = "2026-10-08T12:00:00Z", ["UpdatedUtc"] = "2026-10-08T12:00:00Z" });

            s["MemoryListDto"] = Obj(new Dictionary<string, M>
            {
                ["WorkingDirectory"] = Pstr("The working directory the project scope was resolved for."),
                ["ProjectKey"] = Pstr("The project scope's folder key."),
                ["Enabled"] = Pbool("Whether memory is enabled in settings."),
                ["Memories"] = Parr(Ref("MemoryDto"), "Project memories first, then global, newest first within each.")
            }, new Dictionary<string, object?> { ["WorkingDirectory"] = "/src/app", ["ProjectKey"] = "app-1a2b3c4d5e6f", ["Enabled"] = true, ["Memories"] = new object[0] });

            s["MemorySaveRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["Name"] = Pstr("The name (required)."),
                ["Description"] = PstrNullable("One-line description. Defaults to the first line of Content."),
                ["Content"] = PstrNullable("The full text. Defaults to Description."),
                ["Scope"] = PstrNullable("`project` (default) or `global`."),
                ["WorkingDirectory"] = PstrNullable("Selects the project scope. Defaults to the server's current directory.")
            }, new Dictionary<string, object?> { ["Name"] = "test-command", ["Description"] = "Run tests with dotnet test src/Mux.sln", ["Content"] = null, ["Scope"] = "project", ["WorkingDirectory"] = "/src/app" });
        }
    }
}
