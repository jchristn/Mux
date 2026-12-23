namespace Test.Shared.Suites.RetryRewind
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using Mux.Cli.App;
    using Mux.Core.Checkpoints;
    using Test.Shared.Support;

    /// <summary>
    /// Surface and catalog checks: every locale carries every retry string with the same placeholders as English, the
    /// TUI notice picks the right string, and the desktop app, dashboard, VS Code, and docs are wired to retry.
    /// </summary>
    public static class RetrySurfaceCases
    {
        #region Private-Members

        private static readonly string[] _Locales = { "en", "es", "pt", "fr", "it", "de", "zh", "ar", "ru", "ms", "hi", "ja" };

        private static readonly string[] _TuiKeys =
        {
            "tui.rewind.undoUsage", "tui.rewind.busy", "tui.rewind.nothingToUndo", "tui.rewind.undidConversation",
            "tui.rewind.undidConversationOnly", "tui.rewind.redidConversation", "tui.rewind.nothingToRetry",
            "tui.rewind.retryFailed", "tui.rewind.retryRestored", "tui.rewind.retryConversationOnly",
            "tui.rewind.retryFilesSkipped", "tui.rewind.retryNoCheckpoint"
        };

        private static readonly string[] _DesktopKeys =
        {
            "main.undoUsage", "main.undidConversation", "main.undidConversationOnly", "main.redidConversation",
            "main.retryNothing", "main.retryFailed", "main.retryRestored", "main.retryConversationOnly",
            "main.retryFilesSkipped", "main.retryNoCheckpoint", "main.nav.retry.tip", "main.help.retry", "menu.retryTurn",
            "main.palette.retry", "main.palette.retry.desc"
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("TuiCatalogComplete", "Every locale has every TUI rewind string, translated, with English's placeholders", () =>
            {
                CheckCatalog("tui-sessions.json", _TuiKeys);
                CheckCatalog("tui-skills.json", new[] { "tui.commands.retry" });
            });
            add("DesktopCatalogComplete", "Every locale has every desktop retry string, translated, with English's placeholders", () =>
            {
                CheckCatalog("desktop.json", _DesktopKeys);
            });
            add("TuiNoticePicksString", "The TUI retry notice says which of restored, conversation-only, skipped, or no checkpoint happened", () =>
            {
                string restored = TuiRewindCommands.RetryNotice(Plan(true, true, false));
                string onlyConversation = TuiRewindCommands.RetryNotice(Plan(false, false, false));
                string skipped = TuiRewindCommands.RetryNotice(Plan(true, false, true));
                string noCheckpoint = TuiRewindCommands.RetryNotice(Plan(true, false, false));
                MuxAssert.Contains("files and conversation restored", restored, "restored");
                MuxAssert.Contains("not a git repository", onlyConversation, "conversation only");
                MuxAssert.Contains("different turn", skipped, "skipped");
                MuxAssert.Contains("no checkpoint", noCheckpoint, "no checkpoint");
                MuxAssert.Contains("do it", restored, "prompt shown");
            });
            add("TuiCommandRegistered", "The TUI command catalog has /retry and /undo takes an argument", () =>
            {
                string source = RepositoryRoot.ReadText("src/Mux.Cli/App/TuiCommandCatalogBuilder.cs");
                MuxAssert.Contains("\"mux.retry\"", source, "retry command");
                MuxAssert.Contains("new[] { \"retry\" }", source, "retry alias");
                MuxAssert.Contains("controllers.Session.HandleUndoArgument", source, "undo argument handler");
            });
            add("DesktopWired", "The desktop app routes /retry, has a Retry header button, menu item, palette entry, and mirror rewind handling", () =>
            {
                MuxAssert.Contains("case \"/retry\":", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/DesktopSlashCommandRouter.cs"), "slash");
                MuxAssert.Contains("\"retry\"", RepositoryRoot.ReadText("src/Mux.Desktop.Core/ViewModels/DesktopSlashCommands.cs"), "alias");
                MuxAssert.Contains("menu.retryTurn", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/NativeMenuBuilder.cs"), "menu");
                MuxAssert.Contains("main.palette.retry", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/WindowLauncher.cs"), "palette");
                MuxAssert.Contains("RetryButton", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/MainWindowLayoutBuilder.cs"), "button");
                MuxAssert.Contains("SessionRewound", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/ThreadPersistenceController.cs"), "mirror");
                MuxAssert.Contains("RecordAsync(", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/TurnController.cs"), "records");
                MuxAssert.Contains("conversation.History.Count", RepositoryRoot.ReadText("src/Mux.Desktop/Shell/TurnController.cs"), "records the length");
            });
            add("TuiMirrorWired", "The TUI records the turn length, notifies mirrors of a rewind, and listens for one", () =>
            {
                MuxAssert.Contains("_Context.ConversationHistory.Count", RepositoryRoot.ReadText("src/Mux.Cli/App/TuiTurnRunner.cs"), "records the length");
                MuxAssert.Contains("NotifySessionRewoundAsync", RepositoryRoot.ReadText("src/Mux.Cli/App/TuiRewindCommands.cs"), "notifies");
                MuxAssert.Contains("SessionRewound", RepositoryRoot.ReadText("src/Mux.Cli/App/TuiSessionController.cs"), "listens");
            });
            add("ServerStreamRecordsLength", "The chat stream records the turn-start length with its checkpoint", () =>
            {
                MuxAssert.Contains("TurnStartLengthAsync", RepositoryRoot.ReadText("src/Mux.Server/Routes/ChatStreamHandler.cs"), "length");
            });
            add("DocsCoverRetry", "The REST and WebSocket references, the Postman collection, and the usage guide cover retry and session_rewound", () =>
            {
                MuxAssert.Contains("### `POST /v3.0/api/sessions/{id}/retry`", RepositoryRoot.ReadText("docs/REST_API.md"), "REST");
                string ws = RepositoryRoot.ReadText("WEBSOCKETS_API.md");
                MuxAssert.Contains("### `session_rewound`", ws, "event");
                MuxAssert.Contains("### `notify_rewound`", ws, "action");
                MuxAssert.Contains("/sessions/{{sessionId}}/retry", RepositoryRoot.ReadText("assets/postman/mux.postman_collection.json"), "Postman");
                string usage = RepositoryRoot.ReadText("README.md");
                MuxAssert.Contains("/retry", usage, "usage retry");
                MuxAssert.Contains("/undo --conversation", usage, "usage undo");
            });
            add("DashboardWired", "The dashboard has a Retry action on the last turn, /retry, the SDK call, and session_rewound handling", () =>
            {
                MuxAssert.Contains("retrySession", RepositoryRoot.ReadText("sdk/typescript/src/rest/generated/api/sessions.ts"), "SDK");
                MuxAssert.Contains("onRetryTurn", RepositoryRoot.ReadText("dashboard/src/pages/chat/Transcript.tsx"), "button");
                MuxAssert.Contains("retrySession", RepositoryRoot.ReadText("dashboard/src/pages/chat/useChat.ts"), "call");
                MuxAssert.Contains("session_rewound", RepositoryRoot.ReadText("dashboard/src/pages/chat/useChat.ts"), "event");
            });
            add("VsCodeWired", "VS Code has a Retry action, /retry, the endpoint call, and session_rewound handling", () =>
            {
                string retry = RepositoryRoot.ReadText("src/Mux.VSCode/src/chat/retryTurn.ts");
                MuxAssert.Contains("/retry", retry, "endpoint");
                MuxAssert.Contains("session_rewound", RepositoryRoot.ReadText("src/Mux.VSCode/src/mirror/MirrorClient.ts"), "event");
                string provider = RepositoryRoot.ReadText("src/Mux.VSCode/src/chat/ChatViewProvider.ts");
                MuxAssert.Contains("onSessionRewound", provider, "reload on rewind");
                MuxAssert.Contains("case '/retry':", provider, "slash");
                MuxAssert.Contains("type: 'retry'", RepositoryRoot.ReadText("src/Mux.VSCode/dashboard/chat/main.js"), "button");
            });
        }

        #endregion

        #region Private-Methods

        private static TurnRetryPlan Plan(bool available, bool restored, bool skipped)
        {
            return new TurnRetryPlan
            {
                CanRetry = true,
                Prompt = "do it",
                OriginalPrompt = "do it",
                FilesAvailable = available,
                FilesRestored = restored,
                FilesSkipped = skipped
            };
        }

        private static void CheckCatalog(string file, IEnumerable<string> keys)
        {
            Dictionary<string, string> english = Load("en", file);
            foreach (string locale in _Locales)
            {
                Dictionary<string, string> strings = Load(locale, file);
                foreach (string key in keys)
                {
                    MuxAssert.IsTrue(strings.ContainsKey(key), locale + "/" + file + " has " + key);
                    string value = strings[key];
                    MuxAssert.IsFalse(string.IsNullOrWhiteSpace(value), locale + " " + key + " not blank");
                    MuxAssert.AreEqual(Placeholders(english[key]), Placeholders(value), locale + " " + key + " placeholders");
                    MuxAssert.DoesNotContain("\u2014", value, locale + " " + key + " has no em-dash");
                    if (locale != "en" && locale != "ms")
                    {
                        MuxAssert.IsFalse(value == english[key], locale + " " + key + " is translated");
                    }
                }
            }
        }

        private static Dictionary<string, string> Load(string locale, string file)
        {
            string path = RepositoryRoot.Combine(Path.Combine("src", "Mux.Localization", "Catalog", locale, file));
            Dictionary<string, string>? map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
            return map ?? new Dictionary<string, string>();
        }

        private static string Placeholders(string value)
        {
            List<string> found = new List<string>();
            foreach (Match match in Regex.Matches(value, "\\{\\d+\\}")) found.Add(match.Value);
            found.Sort(StringComparer.Ordinal);
            return string.Join(",", found);
        }

        #endregion
    }
}
