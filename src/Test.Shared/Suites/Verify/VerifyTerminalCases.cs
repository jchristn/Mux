namespace Test.Shared.Suites.Verify
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Rendering;
    using Mux.Core.Agent;
    using Mux.Core.Models;
    using Mux.Localization;
    using Test.Shared.Support;
    using TUIKit;
    using TUIKit.Input;

    /// <summary>
    /// Verify cases for the terminal and desktop surfaces: the localized lines for every outcome, the TUI settings
    /// form round trip, catalog coverage in every locale, and the desktop wiring.
    /// </summary>
    public static class VerifyTerminalCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds an asynchronous case.</param>
        /// <param name="addSync">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Func<CancellationToken, Task>> add, Action<string, string, Action> addSync)
        {
            addSync("TextStarted", "The start line names the command and the attempt", () =>
            {
                string line = VerifyEventText.Started(new VerifyStartedEvent { Command = "make check", Attempt = 3 });
                MuxAssert.Contains("make check", line, "command");
                MuxAssert.Contains("3", line, "attempt");
            });
            addSync("TextOutcomes", "Every outcome has its own line with the exit code or duration", () =>
            {
                string passed = VerifyEventText.Completed(Completed(VerifyCompletedEvent.OutcomePassed, 0, 1234));
                string handed = VerifyEventText.Completed(Completed(VerifyCompletedEvent.OutcomeHandedBack, 7, 5));
                string limit = VerifyEventText.Completed(Completed(VerifyCompletedEvent.OutcomeLimitReached, 8, 5));
                string reported = VerifyEventText.Completed(Completed(VerifyCompletedEvent.OutcomeReported, 9, 5));
                MuxAssert.Contains("1234", passed, "passed shows duration");
                MuxAssert.Contains("7", handed, "handed back shows exit code");
                MuxAssert.Contains("8", limit, "limit shows exit code");
                MuxAssert.Contains("9", reported, "reported shows exit code");
                HashSet<string> distinct = new HashSet<string>(new[] { passed, handed.Replace("7", "#"), limit.Replace("8", "#"), reported.Replace("9", "#") });
                MuxAssert.AreEqual(4, distinct.Count, "four different lines");
            });
            addSync("TextNullThrows", "The line builders reject null events", () =>
            {
                MuxAssert.Throws<ArgumentNullException>(() => VerifyEventText.Started(null!), "started");
                MuxAssert.Throws<ArgumentNullException>(() => VerifyEventText.Completed(null!), "completed");
            });
            addSync("CatalogsComplete", "Every locale has the terminal, settings, and desktop verify strings", () =>
            {
                string root = Path.Combine(RepositoryRoot.Path, "src", "Mux.Localization", "Catalog");
                string[] shell = { "tui.events.verifyStarted", "tui.events.verifyPassed", "tui.events.verifyHandedBack", "tui.events.verifyLimitReached", "tui.events.verifyReported" };
                string[] usage = { "tui.settings.sectionVerify", "tui.settings.verifyCommand", "tui.settings.verifyMaxAttempts" };
                string[] desktop = { "main.verifyStarted", "main.verifyPassed", "main.verifyHandedBack", "main.verifyLimitReached", "main.verifyReported", "settings.verifyCommand", "settings.verifyCommand.tip", "settings.verifyAttempts", "settings.verifyAttempts.tip" };
                int locales = 0;
                foreach (string dir in Directory.GetDirectories(root))
                {
                    locales++;
                    RequireKeys(Path.Combine(dir, "tui-shell.json"), shell);
                    RequireKeys(Path.Combine(dir, "tui-usage.json"), usage);
                    RequireKeys(Path.Combine(dir, "desktop.json"), desktop);
                }

                MuxAssert.IsTrue(locales >= 12, "checked every locale: " + locales);
            });
            add("TuiFormShowsAndKeeps", "The TUI settings form shows the verify section and keeps the values on save", (CancellationToken ct) =>
            {
                MuxSettings settings = new MuxSettings();
                settings.Verify.Command = "make check";
                settings.Verify.MaxAttempts = 4;
                SettingsFormModal modal = new SettingsFormModal("Settings", settings);
                CellBuffer buffer = new CellBuffer(100, 200);
                modal.Render(new BufferSurface(buffer));
                string frame = Plain(buffer);
                MuxAssert.Contains(Loc.T("tui.settings.verifyCommand"), frame, "command field");
                MuxAssert.Contains("make check", frame, "command value");
                modal.HandleKey(KeyEvent.Special(KeyCode.Enter));
                MuxAssert.IsTrue(modal.IsClosed, "form saved");
                MuxAssert.AreEqual("make check", settings.Verify.Command, "command kept");
                MuxAssert.AreEqual(4, settings.Verify.MaxAttempts, "attempts kept");
                return Task.CompletedTask;
            });
            add("TuiFormRejectsAttemptsOutOfRange", "The TUI settings form refuses verify attempts above the limit", (CancellationToken ct) =>
            {
                MuxSettings settings = new MuxSettings();
                SettingsFormModal modal = new SettingsFormModal("Settings", settings);
                for (int i = 0; i < 7; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Tab));
                for (int i = 0; i < 4; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Backspace));
                modal.HandlePaste("99");
                modal.HandleKey(KeyEvent.Special(KeyCode.Enter));
                MuxAssert.IsFalse(modal.IsClosed, "invalid attempts keep the form open");
                CellBuffer buffer = new CellBuffer(100, 200);
                modal.Render(new BufferSurface(buffer));
                string expected = Loc.T("tui.settings.between", Loc.T("tui.settings.verifyMaxAttempts"), "0", VerifySettings.MaxAttemptsLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
                MuxAssert.Contains(expected, Plain(buffer), "the range error is drawn under the verify attempts field");
                MuxAssert.AreEqual(2, settings.Verify.MaxAttempts, "settings untouched");
                return Task.CompletedTask;
            });
            addSync("DesktopWiring", "The desktop transcript and settings window handle verify", () =>
            {
                string desktop = Path.Combine(RepositoryRoot.Path, "src", "Mux.Desktop");
                string transcript = File.ReadAllText(Path.Combine(desktop, "Shell", "TranscriptRenderer.cs"));
                MuxAssert.Contains("case VerifyStartedEvent", transcript, "start notice");
                MuxAssert.Contains("case VerifyCompletedEvent", transcript, "result notice");
                string text = File.ReadAllText(Path.Combine(desktop, "Shell", "DesktopVerifyText.cs"));
                foreach (string outcome in new[] { "OutcomePassed", "OutcomeHandedBack", "OutcomeLimitReached" }) MuxAssert.Contains(outcome, text, outcome);
                string window = File.ReadAllText(Path.Combine(desktop, "Views", "SettingsWindow.cs"));
                MuxAssert.Contains("_Settings.Verify.Command = ", window, "saves the command");
                MuxAssert.Contains("_Settings.Verify.MaxAttempts = ", window, "saves the attempts");
                MuxAssert.Contains("_VerifyCommand.Text = _Settings.Verify.Command", window, "loads the command");
            });
        }

        #endregion

        #region Private-Methods

        private static VerifyCompletedEvent Completed(string outcome, int exitCode, long durationMs)
        {
            return new VerifyCompletedEvent
            {
                Command = "make check",
                Attempt = 1,
                Passed = outcome == VerifyCompletedEvent.OutcomePassed,
                ExitCode = exitCode,
                DurationMs = durationMs,
                Outcome = outcome
            };
        }

        private static void RequireKeys(string path, string[] keys)
        {
            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
            {
                foreach (string key in keys)
                {
                    MuxAssert.IsTrue(doc.RootElement.TryGetProperty(key, out JsonElement value) && value.GetString()!.Trim().Length > 0, path + " has " + key);
                }
            }
        }

        private static string Plain(CellBuffer buffer)
        {
            List<string> rows = new List<string>();
            for (int y = 0; y < buffer.Height; y++)
            {
                System.Text.StringBuilder line = new System.Text.StringBuilder();
                for (int x = 0; x < buffer.Width; x++)
                {
                    Cell cell = buffer.Get(x, y);
                    if (!cell.IsContinuation) line.Append(string.IsNullOrEmpty(cell.Grapheme) ? " " : cell.Grapheme);
                }

                rows.Add(line.ToString().TrimEnd());
            }

            return string.Join("\n", rows);
        }

        #endregion
    }
}
