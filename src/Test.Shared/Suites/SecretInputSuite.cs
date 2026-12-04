namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Cli.Commands;
    using Mux.Desktop.I18n;
    using Mux.Server;
    using Touchstone.Core;
    using TUIKit.Widgets;

    /// <summary>
    /// Show/hide toggles on password and key fields: the console reader behind <c>mux cloud login</c>, the terminal
    /// UI's Ctrl+R hint, and the desktop strings (the web dashboard's PasswordInput is covered in dashboard/).
    /// </summary>
    public static class SecretInputSuite
    {
        private const string Suite = "SecretInput";

        private static readonly string[] Locales = { "en", "es", "pt", "fr", "it", "de", "zh", "ar", "ru", "ms", "hi" };

        private static readonly string[] RevealKeys = { "act.showPassword", "act.hidePassword", "act.showKey", "act.hideKey" };

        /// <summary>
        /// Create the suite.
        /// </summary>
        /// <returns>The suite descriptor.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Show/hide toggles on password and key fields", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "ConsoleReaderMasksAndReveals", "mux cloud login echoes * per character, Ctrl+R shows the text in place and hides it again", (CancellationToken ct) =>
                {
                    StringWriter echo = new StringWriter();
                    string value = MaskedLineReader.Read(Keys(Typed("abc"), CtrlR(), Typed("d"), Backspace(), CtrlR(), Typed("e"), Control('\t'), Enter()), echo);
                    MuxAssert.AreEqual("abce", value, "value keeps every typed character, minus the deleted one; Tab is ignored");
                    MuxAssert.AreEqual("***" + "\b\b\babc" + "d" + "\b \b" + "\b\b\b***" + "*", echo.ToString(), "masked, revealed in place, masked again");
                    MuxAssert.DoesNotContain("abce", echo.ToString(), "the final value is never echoed while hidden");
                    return Task.CompletedTask;
                }),
                new TestCaseDescriptor(Suite, "ConsoleReaderBackspaceOnEmpty", "Backspace on an empty value writes nothing", (CancellationToken ct) =>
                {
                    StringWriter echo = new StringWriter();
                    string value = MaskedLineReader.Read(Keys(Backspace(), CtrlR(), CtrlR(), Enter()), echo);
                    MuxAssert.AreEqual(string.Empty, value, "empty");
                    MuxAssert.AreEqual(string.Empty, echo.ToString(), "nothing to erase or redraw");
                    return Task.CompletedTask;
                }),
                new TestCaseDescriptor(Suite, "TerminalHintFollowsFocusAndState", "The Ctrl+R hint appears only for a focused masked field and says show or hide", (CancellationToken ct) =>
                {
                    TextField secret = SecretFields.Create();
                    MuxAssert.IsTrue(secret.IsMasked, "masked by default");
                    MuxAssert.AreEqual("Ctrl+R show password", SecretFields.Hint(secret, "password"), "hidden");
                    secret.IsRevealed = true;
                    MuxAssert.AreEqual("Ctrl+R hide password", SecretFields.Hint(secret, "password"), "revealed");
                    MuxAssert.IsNull(SecretFields.Hint(new TextField(), "key"), "plain fields get no hint");
                    MuxAssert.IsNull(SecretFields.Hint(null, "key"), "no focus, no hint");
                    return Task.CompletedTask;
                }),
                new TestCaseDescriptor(Suite, "DesktopStringsTranslated", "The desktop has the reveal labels in every locale", (CancellationToken ct) =>
                {
                    LocalizationService service = new LocalizationService();
                    foreach (string locale in Locales)
                    {
                        service.SetActiveLocale(locale);
                        foreach (string key in RevealKeys)
                        {
                            string text = service.Get(key);
                            MuxAssert.IsFalse(string.IsNullOrWhiteSpace(text) || text == key, locale + " " + key);
                            if (locale != "en") MuxAssert.AreNotEqual(EnglishOf(key), text, locale + " " + key + " is translated");
                        }
                    }

                    return Task.CompletedTask;
                })
            });
        }

        private static string EnglishOf(string key)
        {
            LocalizationService en = new LocalizationService();
            en.SetActiveLocale("en");
            return en.Get(key);
        }

        private static Func<ConsoleKeyInfo> Keys(params IEnumerable<ConsoleKeyInfo>[] groups)
        {
            Queue<ConsoleKeyInfo> queue = new Queue<ConsoleKeyInfo>();
            foreach (IEnumerable<ConsoleKeyInfo> group in groups)
            {
                foreach (ConsoleKeyInfo key in group) queue.Enqueue(key);
            }

            return () => queue.Dequeue();
        }

        private static IEnumerable<ConsoleKeyInfo> Typed(string text)
        {
            foreach (char c in text) yield return new ConsoleKeyInfo(c, (ConsoleKey)char.ToUpperInvariant(c), false, false, false);
        }

        private static IEnumerable<ConsoleKeyInfo> CtrlR()
        {
            yield return new ConsoleKeyInfo('\u0012', ConsoleKey.R, false, false, true);
        }

        private static IEnumerable<ConsoleKeyInfo> Backspace()
        {
            yield return new ConsoleKeyInfo('\b', ConsoleKey.Backspace, false, false, false);
        }

        private static IEnumerable<ConsoleKeyInfo> Control(char c)
        {
            yield return new ConsoleKeyInfo(c, ConsoleKey.Tab, false, false, false);
        }

        private static IEnumerable<ConsoleKeyInfo> Enter()
        {
            yield return new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false);
        }
    }
}
