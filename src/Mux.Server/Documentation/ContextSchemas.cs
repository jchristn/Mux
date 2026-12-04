namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Context</c> operations.
    /// </summary>
    internal static class ContextSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["FileContextRequestDto"] = Obj(new Dictionary<string, M>
            {
                ["path"] = Pstr("The file path (used for the map note and outline heuristics)."),
                ["content"] = Pstr("The full file contents."),
                ["mode"] = PstrNullable("Large-file mode: `map`, `summarize`, or `truncate`. Null uses the configured default."),
                ["endpointName"] = PstrNullable("The endpoint whose context window sizes the inline threshold. Null uses the default endpoint."),
                ["inlineThresholdBytes"] = PintNullable("Explicit inline size gate in bytes; overrides the context-window-derived threshold. Null derives it from the endpoint's context window."),
                ["headLines"] = PintNullable("Leading lines to include in a map/truncation. Null uses a default."),
                ["summaryChunkLines"] = PintNullable("Lines per summarizer chunk. Null uses the configured default.")
            }, new Dictionary<string, object?> { ["path"] = "src/big.cs", ["content"] = "…file contents…", ["mode"] = "map", ["inlineThresholdBytes"] = null, ["headLines"] = null, ["summaryChunkLines"] = null });

            s["FileContextResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["text"] = Pstr("The context block text to feed the model."),
                ["mode"] = Pstr("The mode actually used: `map`, `summarize`, or `truncate`."),
                ["inlined"] = Pbool("Whether the file was small enough to be inlined whole."),
                ["outlineEntryCount"] = Pint("The number of outline entries emitted."),
                ["fromCache"] = Pbool("Whether a summary was served from the cache.")
            }, new Dictionary<string, object?> { ["text"] = "Structural map (12 entries): …", ["mode"] = "map", ["inlined"] = false, ["outlineEntryCount"] = 12, ["fromCache"] = false });

            s["ProjectInstructionsDto"] = Obj(new Dictionary<string, M>
            {
                ["workingDirectory"] = Pstr("The working directory the files were resolved for."),
                ["enabled"] = Pbool("Whether project instructions are enabled in settings."),
                ["sources"] = Parr(Pstr("An absolute file path."), "The files included, in prompt order (user file, then outer to inner)."),
                ["droppedSources"] = Parr(Pstr("An absolute file path."), "Files left out because the size cap was reached."),
                ["totalBytes"] = Pint("The UTF-8 byte count of the included content.", "int64"),
                ["truncated"] = Pbool("Whether the size cap dropped or cut a file."),
                ["text"] = Pstr("The combined text placed in the system prompt.")
            }, new Dictionary<string, object?> { ["workingDirectory"] = "/src/app", ["enabled"] = true, ["sources"] = new[] { "/src/app/AGENTS.md" }, ["droppedSources"] = new string[0], ["totalBytes"] = 812, ["truncated"] = false, ["text"] = "### AGENTS.md\nRun tests with dotnet test." });

            s["FileCompletionDto"] = Obj(new Dictionary<string, M>
            {
                ["workingDirectory"] = Pstr("The working directory the paths are relative to."),
                ["prefix"] = Pstr("The text that was matched."),
                ["paths"] = Parr(Pstr("A relative path; directories end with `/`."), "Matching paths, best first."),
                ["mentions"] = Parr(Pstr("A mention, for example `@src/app.ts`."), "The same paths formatted as mentions (quoted when they contain spaces).")
            }, new Dictionary<string, object?> { ["workingDirectory"] = "/src/app", ["prefix"] = "app", ["paths"] = new[] { "src/app.ts", "src/app.test.ts" }, ["mentions"] = new[] { "@src/app.ts", "@src/app.test.ts" } });
        }
    }
}
