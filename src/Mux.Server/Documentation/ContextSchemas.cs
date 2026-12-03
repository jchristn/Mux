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
                ["Path"] = Pstr("The file path (used for the map note and outline heuristics)."),
                ["Content"] = Pstr("The full file contents."),
                ["Mode"] = PstrNullable("Large-file mode: `map`, `summarize`, or `truncate`. Null uses the configured default."),
                ["EndpointName"] = PstrNullable("The endpoint whose context window sizes the inline threshold. Null uses the default endpoint."),
                ["InlineThresholdBytes"] = PintNullable("Explicit inline size gate in bytes; overrides the context-window-derived threshold. Null derives it from the endpoint's context window."),
                ["HeadLines"] = PintNullable("Leading lines to include in a map/truncation. Null uses a default."),
                ["SummaryChunkLines"] = PintNullable("Lines per summarizer chunk. Null uses the configured default.")
            }, new Dictionary<string, object?> { ["Path"] = "src/big.cs", ["Content"] = "…file contents…", ["Mode"] = "map", ["InlineThresholdBytes"] = null, ["HeadLines"] = null, ["SummaryChunkLines"] = null });

            s["FileContextResponseDto"] = Obj(new Dictionary<string, M>
            {
                ["Text"] = Pstr("The context block text to feed the model."),
                ["Mode"] = Pstr("The mode actually used: `map`, `summarize`, or `truncate`."),
                ["Inlined"] = Pbool("Whether the file was small enough to be inlined whole."),
                ["OutlineEntryCount"] = Pint("The number of outline entries emitted."),
                ["FromCache"] = Pbool("Whether a summary was served from the cache.")
            }, new Dictionary<string, object?> { ["Text"] = "Structural map (12 entries): …", ["Mode"] = "map", ["Inlined"] = false, ["OutlineEntryCount"] = 12, ["FromCache"] = false });

            s["ProjectInstructionsDto"] = Obj(new Dictionary<string, M>
            {
                ["WorkingDirectory"] = Pstr("The working directory the files were resolved for."),
                ["Enabled"] = Pbool("Whether project instructions are enabled in settings."),
                ["Sources"] = Parr(Pstr("An absolute file path."), "The files included, in prompt order (user file, then outer to inner)."),
                ["DroppedSources"] = Parr(Pstr("An absolute file path."), "Files left out because the size cap was reached."),
                ["TotalBytes"] = Pint("The UTF-8 byte count of the included content.", "int64"),
                ["Truncated"] = Pbool("Whether the size cap dropped or cut a file."),
                ["Text"] = Pstr("The combined text placed in the system prompt.")
            }, new Dictionary<string, object?> { ["WorkingDirectory"] = "/src/app", ["Enabled"] = true, ["Sources"] = new[] { "/src/app/AGENTS.md" }, ["DroppedSources"] = new string[0], ["TotalBytes"] = 812, ["Truncated"] = false, ["Text"] = "### AGENTS.md\nRun tests with dotnet test." });

            s["FileCompletionDto"] = Obj(new Dictionary<string, M>
            {
                ["WorkingDirectory"] = Pstr("The working directory the paths are relative to."),
                ["Prefix"] = Pstr("The text that was matched."),
                ["Paths"] = Parr(Pstr("A relative path; directories end with `/`."), "Matching paths, best first."),
                ["Mentions"] = Parr(Pstr("A mention, for example `@src/app.ts`."), "The same paths formatted as mentions (quoted when they contain spaces).")
            }, new Dictionary<string, object?> { ["WorkingDirectory"] = "/src/app", ["Prefix"] = "app", ["Paths"] = new[] { "src/app.ts", "src/app.test.ts" }, ["Mentions"] = new[] { "@src/app.ts", "@src/app.test.ts" } });
        }
    }
}
