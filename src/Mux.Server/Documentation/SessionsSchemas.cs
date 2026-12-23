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
                ["labels"] = Parr(Pstr("A label."), "The session's freeform labels."),
                ["tags"] = Parr(Ref("SessionTagDto"), "The session's key/value tags."),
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
                ["labels"] = Parr(Pstr("A label."), "The session's freeform labels."),
                ["tags"] = Parr(Ref("SessionTagDto"), "The session's key/value tags."),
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
                ["id"] = PstrNullable("On create only: an id to use instead of a new `ses_` id. Ignored on replace."),
                ["labels"] = ParrNullable(Pstr("A label."), "Freeform labels (normalized; omitted keeps none)."),
                ["tags"] = ParrNullable(Ref("SessionTagDto"), "Key/value tags."),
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
            }, new List<string> { "endpointName", "model", "messages" }, "A saved conversation to create or replace.");

            s["SessionTagDto"] = Obj(new Dictionary<string, M>
            {
                ["key"] = Pstr("The normalized tag key."),
                ["value"] = Pstr("The tag value.")
            }, new Dictionary<string, object?> { ["key"] = "ticket", ["value"] = "MUX-42" });

            s["SessionMetadataPatch"] = Obj(new Dictionary<string, M>
            {
                ["addLabels"] = ParrNullable(Pstr("A label."), "Labels to add (normalized; deduplicated case-insensitively)."),
                ["removeLabels"] = ParrNullable(Pstr("A label."), "Labels to remove."),
                ["setTags"] = ParrNullable(Ref("SessionTagDto"), "Tags to set or replace by key."),
                ["removeTagKeys"] = ParrNullable(Pstr("A tag key."), "Tag keys to remove.")
            }, new Dictionary<string, object?> { ["addLabels"] = new object[] { "wip" }, ["setTags"] = new object[] { new Dictionary<string, object?> { ["key"] = "ticket", ["value"] = "MUX-42" } } }, null, "Label and tag edits; adds and sets apply before removals.");

            s["SessionDeleteRequest"] = Obj(new Dictionary<string, M>
            {
                ["ids"] = Parr(Pstr("A session id."), "The sessions to delete.")
            }, new Dictionary<string, object?> { ["ids"] = new object[] { "ses_2Vh8yX0mQe3Lr7Tq9Wb1Kc5Nd4Fg6Hj" } }, new List<string> { "ids" });

            s["SessionCompactRequest"] = Obj(new Dictionary<string, M>
            {
                ["endpoint"] = PstrNullable("The endpoint that writes the summary; null uses the session's endpoint, then the default.")
            }, new Dictionary<string, object?> { ["endpoint"] = "ollama-local" });

            s["SessionRetryRequest"] = Obj(new Dictionary<string, M>
            {
                ["prompt"] = PstrNullable("Replacement prompt text; null or blank reruns the last prompt."),
                ["restoreFiles"] = PboolNullable("Restore the files the last turn changed (git work trees only). Null or omitted means true.")
            }, new Dictionary<string, object?> { ["prompt"] = "Fix the failing test, and keep the public API unchanged.", ["restoreFiles"] = true });

            s["SessionRetryResult"] = Obj(new Dictionary<string, M>
            {
                ["sessionId"] = Pstr("The session."),
                ["prompt"] = Pstr("The prompt to run again: the edited text, or the original."),
                ["originalPrompt"] = Pstr("The last turn's prompt as it was saved."),
                ["messagesBefore"] = Pint("Messages before the rewind."),
                ["messagesAfter"] = Pint("Messages after the rewind."),
                ["removedCount"] = Pint("Messages cut."),
                ["isRepository"] = Pbool("Whether the working directory is a git work tree, so files can be restored."),
                ["filesRestored"] = Pbool("Whether the files were restored to the state before the last turn."),
                ["filesSkipped"] = Pbool("True when the newest checkpoint belongs to a different turn, so the files were left alone."),
                ["messages"] = Parr(Ref("ChatMessageDto"), "The conversation after the rewind, oldest first: send it with the prompt.")
            }, new Dictionary<string, object?> { ["sessionId"] = "ses_2Vh8yX0mQe3Lr7Tq9Wb1Kc5Nd4Fg6Hj", ["prompt"] = "Fix the failing test.", ["originalPrompt"] = "Fix the failing test.", ["messagesBefore"] = 6, ["messagesAfter"] = 4, ["removedCount"] = 2, ["isRepository"] = true, ["filesRestored"] = true, ["filesSkipped"] = false, ["messages"] = new object[0] });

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
