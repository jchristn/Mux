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
                ["id"] = Pstr("The memory id: its slug, unique within its scope."),
                ["name"] = Pstr("The memory's name as written."),
                ["scope"] = Pstr("`project` or `global`."),
                ["description"] = Pstr("The one-line description shown in the prompt index."),
                ["content"] = Pstr("The full text."),
                ["createdUtc"] = Pstr("When it was created (UTC)."),
                ["updatedUtc"] = Pstr("When it was last changed (UTC).")
            }, new Dictionary<string, object?> { ["id"] = "test-command", ["name"] = "test-command", ["scope"] = "project", ["description"] = "Run tests with dotnet test src/Mux.sln", ["content"] = "Run tests with dotnet test src/Mux.sln", ["createdUtc"] = "2026-10-08T12:00:00Z", ["updatedUtc"] = "2026-10-08T12:00:00Z" });

            s["MemorySettingsDto"] = Obj(new Dictionary<string, M>
            {
                ["workingDirectory"] = Pstr("The working directory the project scope was resolved for."),
                ["projectKey"] = Pstr("The project scope's folder key."),
                ["enabled"] = Pbool("Whether memory is enabled in settings.")
            }, new Dictionary<string, object?> { ["workingDirectory"] = "/src/app", ["projectKey"] = "app-1a2b3c4d5e6f", ["enabled"] = true });

            s["MemoryUpdateRequest"] = Obj(new Dictionary<string, M>
            {
                ["description"] = PstrNullable("One-line description. Blank derives one from the content."),
                ["content"] = PstrNullable("The full text.")
            }, new Dictionary<string, object?> { ["description"] = "Run tests with dotnet test", ["content"] = "Run tests with dotnet test src/Mux.sln" });

            s["MemorySaveRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["name"] = PstrNullable("The name (required)."),
                ["description"] = PstrNullable("One-line description. Defaults to the first line of Content."),
                ["content"] = PstrNullable("The full text. Defaults to Description."),
                ["scope"] = PstrNullable("`project` (default) or `global`."),
                ["workingDirectory"] = PstrNullable("Selects the project scope. Defaults to the server's current directory.")
            }, new Dictionary<string, object?> { ["name"] = "test-command", ["description"] = "Run tests with dotnet test src/Mux.sln", ["content"] = null, ["scope"] = "project", ["workingDirectory"] = "/src/app" });
        }
    }
}
