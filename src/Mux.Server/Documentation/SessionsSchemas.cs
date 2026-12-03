namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Sessions</c> operations.
    /// </summary>
    internal static class SessionsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["SessionSummary"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("Session id."),
                ["Title"] = Pstr("Session title."),
                ["EndpointName"] = Pstr("Endpoint name captured with the session."),
                ["Model"] = Pstr("Model captured with the session."),
                ["CreatedUtc"] = Pstr("UTC creation time.", "date-time"),
                ["UpdatedUtc"] = Pstr("UTC last-updated time.", "date-time"),
                ["MessageCount"] = Pint("Number of messages in the conversation."),
                ["WorkingDirectory"] = Pstr("The working directory the session's tools run in (empty when none was recorded).")
            }, new Dictionary<string, object?>
            {
                ["Id"] = "9f1c…", ["Title"] = "Refactor the auth module", ["EndpointName"] = "openai-gpt4o",
                ["Model"] = "gpt-4o", ["MessageCount"] = 8, ["WorkingDirectory"] = "/src/app"
            });

            s["WorkspaceDto"] = Obj(new Dictionary<string, M>
            {
                ["Path"] = Pstr("Absolute directory path."),
                ["Name"] = Pstr("The folder name, for display."),
                ["Source"] = Pstr("`recent` (a saved session ran there) or `home`."),
                ["LastUsedUtc"] = PstrNullable("Most recent session update in this directory (UTC); null for the home directory."),
                ["SessionCount"] = Pint("Number of saved sessions that ran in this directory.")
            }, new Dictionary<string, object?> { ["Path"] = "/src/app", ["Name"] = "app", ["Source"] = "recent", ["LastUsedUtc"] = "2026-11-17T12:00:00Z", ["SessionCount"] = 3 });

            s["SessionDetailDto"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = Pstr("Session id."),
                ["Title"] = Pstr("Session title."),
                ["EndpointName"] = Pstr("Endpoint name captured with the session."),
                ["Model"] = Pstr("Model captured with the session."),
                ["WorkingDirectory"] = Pstr("The working directory the session's tools run in (empty when none was recorded)."),
                ["Messages"] = Parr(Ref("ChatMessageDto"), "The conversation messages, oldest first.")
            }, new Dictionary<string, object?>
            {
                ["Id"] = "9f1c…", ["Title"] = "Refactor the auth module", ["EndpointName"] = "openai-gpt4o", ["Model"] = "gpt-4o",
                ["Messages"] = new object[] { new Dictionary<string, object?> { ["Role"] = "user", ["Content"] = "Let's start." } }
            });

            s["SessionSaveRequest"] = Obj(new Dictionary<string, M>
            {
                ["Id"] = PstrNullable("Session id to update; empty to create a new one."),
                ["Title"] = PstrNullable("Optional title; blank derives one from the first user message."),
                ["EndpointName"] = Pstr("Endpoint name to record."),
                ["Model"] = Pstr("Model to record."),
                ["Messages"] = Parr(Ref("ChatMessageDto"), "The conversation messages to persist, oldest first.")
            }, new Dictionary<string, object?>
            {
                ["Id"] = "", ["Title"] = "", ["EndpointName"] = "openai-gpt4o", ["Model"] = "gpt-4o",
                ["Messages"] = new object[]
                {
                    new Dictionary<string, object?> { ["Role"] = "user", ["Content"] = "Hello" },
                    new Dictionary<string, object?> { ["Role"] = "assistant", ["Content"] = "Hi! How can I help?" }
                }
            }, new List<string> { "EndpointName", "Model", "Messages" }, "Create or update (upsert) a saved conversation.");

            s["SessionExportDto"] = Obj(new Dictionary<string, M>
            {
                ["Format"] = Pstr("Format extension (`md` or `html`)."),
                ["Filename"] = Pstr("Suggested download filename."),
                ["Content"] = Pstr("The rendered document content.")
            }, new Dictionary<string, object?> { ["Format"] = "md", ["Filename"] = "refactor-the-auth-module.md", ["Content"] = "# Refactor the auth module\n\n**user:** …" });

            s["SessionCompactRequest"] = Obj(new Dictionary<string, M>
            {
                ["Endpoint"] = PstrNullable("The endpoint that writes the summary; null uses the session's endpoint, then the default.")
            }, new Dictionary<string, object?> { ["Endpoint"] = "ollama-local" });

            s["SessionCompactResult"] = Obj(new Dictionary<string, M>
            {
                ["Compacted"] = Pbool("Whether the conversation changed."),
                ["Message"] = Pstr("The outcome."),
                ["Endpoint"] = Pstr("The endpoint that wrote the summary."),
                ["MessagesBefore"] = Pint("Messages before."),
                ["MessagesAfter"] = Pint("Messages after."),
                ["EstimatedTokensBefore"] = Pint("Estimated tokens before."),
                ["EstimatedTokensAfter"] = Pint("Estimated tokens after."),
                ["ContextWindow"] = Pint("The endpoint's context window in tokens.")
            }, new Dictionary<string, object?> { ["Compacted"] = true, ["Message"] = "Compacted 12 messages.", ["Endpoint"] = "ollama-local", ["MessagesBefore"] = 30, ["MessagesAfter"] = 9, ["EstimatedTokensBefore"] = 21000, ["EstimatedTokensAfter"] = 4200, ["ContextWindow"] = 32768 });
        }
    }
}
