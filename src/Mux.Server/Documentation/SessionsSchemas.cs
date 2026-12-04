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
                ["id"] = Pstr("Session id."),
                ["title"] = Pstr("Session title."),
                ["endpointName"] = Pstr("Endpoint name captured with the session."),
                ["model"] = Pstr("Model captured with the session."),
                ["createdUtc"] = Pstr("UTC creation time.", "date-time"),
                ["updatedUtc"] = Pstr("UTC last-updated time.", "date-time"),
                ["messageCount"] = Pint("Number of messages in the conversation."),
                ["workingDirectory"] = Pstr("The working directory the session's tools run in (empty when none was recorded).")
            }, new Dictionary<string, object?>
            {
                ["id"] = "9f1c…", ["title"] = "Refactor the auth module", ["endpointName"] = "openai-gpt4o",
                ["model"] = "gpt-4o", ["messageCount"] = 8, ["workingDirectory"] = "/src/app"
            });

            s["WorkspaceDto"] = Obj(new Dictionary<string, M>
            {
                ["path"] = Pstr("Absolute directory path."),
                ["name"] = Pstr("The folder name, for display."),
                ["source"] = Pstr("`recent` (a saved session ran there) or `home`."),
                ["lastUsedUtc"] = PstrNullable("Most recent session update in this directory (UTC); null for the home directory."),
                ["sessionCount"] = Pint("Number of saved sessions that ran in this directory.")
            }, new Dictionary<string, object?> { ["path"] = "/src/app", ["name"] = "app", ["source"] = "recent", ["lastUsedUtc"] = "2026-11-17T12:00:00Z", ["sessionCount"] = 3 });

            s["SessionDetailDto"] = Obj(new Dictionary<string, M>
            {
                ["id"] = Pstr("Session id."),
                ["title"] = Pstr("Session title."),
                ["endpointName"] = Pstr("Endpoint name captured with the session."),
                ["model"] = Pstr("Model captured with the session."),
                ["workingDirectory"] = Pstr("The working directory the session's tools run in (empty when none was recorded)."),
                ["messages"] = Parr(Ref("ChatMessageDto"), "The conversation messages, oldest first.")
            }, new Dictionary<string, object?>
            {
                ["id"] = "9f1c…", ["title"] = "Refactor the auth module", ["endpointName"] = "openai-gpt4o", ["model"] = "gpt-4o",
                ["messages"] = new object[] { new Dictionary<string, object?> { ["role"] = "user", ["content"] = "Let's start." } }
            });

            s["SessionSaveRequest"] = Obj(new Dictionary<string, M>
            {
                ["id"] = PstrNullable("Session id to update; empty to create a new one."),
                ["title"] = PstrNullable("Optional title; blank derives one from the first user message."),
                ["endpointName"] = Pstr("Endpoint name to record."),
                ["model"] = Pstr("Model to record."),
                ["messages"] = Parr(Ref("ChatMessageDto"), "The conversation messages to persist, oldest first.")
            }, new Dictionary<string, object?>
            {
                ["id"] = "", ["title"] = "", ["endpointName"] = "openai-gpt4o", ["model"] = "gpt-4o",
                ["messages"] = new object[]
                {
                    new Dictionary<string, object?> { ["role"] = "user", ["content"] = "Hello" },
                    new Dictionary<string, object?> { ["role"] = "assistant", ["content"] = "Hi! How can I help?" }
                }
            }, new List<string> { "endpointName", "model", "messages" }, "Create or update (upsert) a saved conversation.");

            s["SessionExportDto"] = Obj(new Dictionary<string, M>
            {
                ["format"] = Pstr("Format extension (`md` or `html`)."),
                ["filename"] = Pstr("Suggested download filename."),
                ["content"] = Pstr("The rendered document content.")
            }, new Dictionary<string, object?> { ["format"] = "md", ["filename"] = "refactor-the-auth-module.md", ["content"] = "# Refactor the auth module\n\n**user:** …" });

            s["SessionCompactRequest"] = Obj(new Dictionary<string, M>
            {
                ["endpoint"] = PstrNullable("The endpoint that writes the summary; null uses the session's endpoint, then the default.")
            }, new Dictionary<string, object?> { ["endpoint"] = "ollama-local" });

            s["SessionCompactResult"] = Obj(new Dictionary<string, M>
            {
                ["compacted"] = Pbool("Whether the conversation changed."),
                ["message"] = Pstr("The outcome."),
                ["endpoint"] = Pstr("The endpoint that wrote the summary."),
                ["messagesBefore"] = Pint("Messages before."),
                ["messagesAfter"] = Pint("Messages after."),
                ["estimatedTokensBefore"] = Pint("Estimated tokens before."),
                ["estimatedTokensAfter"] = Pint("Estimated tokens after."),
                ["contextWindow"] = Pint("The endpoint's context window in tokens.")
            }, new Dictionary<string, object?> { ["compacted"] = true, ["message"] = "Compacted 12 messages.", ["endpoint"] = "ollama-local", ["messagesBefore"] = 30, ["messagesAfter"] = 9, ["estimatedTokensBefore"] = 21000, ["estimatedTokensAfter"] = 4200, ["contextWindow"] = 32768 });
        }
    }
}
