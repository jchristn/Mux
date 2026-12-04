namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Agent;
    using Mux.Core.Enums;
    using Mux.Core.Jobs;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// The TUI renders under the pseudo-locales and Arabic (ENDPOINT_SYNC_PLAN.md task P4.2): with text 35% longer
    /// (<c>qps-ploc</c>) or wrapped in right-to-left marks (<c>qps-rtl</c>, <c>ar</c>), the idle shell, the main modals,
    /// and very small terminals render without an exception, and the chrome really is localized.
    /// </summary>
    public static class PseudoLocaleRenderSuite
    {
        private const string SuiteId = "PseudoLocaleRender";

        private static readonly Action<MuxTuiApp>[] _Screens = new Action<MuxTuiApp>[]
        {
            (MuxTuiApp app) => { },
            (MuxTuiApp app) => app.OpenSettingsModal(),
            (MuxTuiApp app) => app.OpenThemeSelector(),
            (MuxTuiApp app) => app.OpenEffortSelector(),
            (MuxTuiApp app) => app.RequestApprovalAsync(new ToolCall { Id = "t1", Name = "write_file", Arguments = "{}" }),
        };

        private static readonly int[][] _Sizes = new[] { new[] { 120, 30 }, new[] { 60, 16 }, new[] { 24, 8 }, new[] { 8, 3 } };

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(SuiteId, "TUI renders under pseudo-locales", new List<TestCaseDescriptor>
            {
                Renders(LocaleRegistry.PseudoExpansionCode),
                Renders(LocaleRegistry.PseudoRightToLeftCode),
                Renders("ar"),
                new TestCaseDescriptor(SuiteId, "ChromeIsLocalized", "Under qps-ploc the footer and transcript header differ from English", async (CancellationToken ct) =>
                {
                    string english = await FooterAsync("en").ConfigureAwait(false);
                    string pseudo = await FooterAsync(LocaleRegistry.PseudoExpansionCode).ConfigureAwait(false);
                    MuxAssert.AreNotEqual(english, pseudo, "footer follows the locale");
                    MuxAssert.Contains("[", pseudo, "pseudo brackets visible");
                }),
            });
        }

        private static TestCaseDescriptor Renders(string locale)
        {
            string id = "Renders_" + locale.Replace("-", "_", StringComparison.Ordinal);
            return new TestCaseDescriptor(SuiteId, id, "Shell, modals, and tiny terminals render under " + locale, async (CancellationToken ct) =>
            {
                await WithLocaleAsync(locale, async () =>
                {
                    foreach (int[] size in _Sizes)
                    {
                        foreach (Action<MuxTuiApp> open in _Screens)
                        {
                            HeadlessBackend backend = new HeadlessBackend(size[0], size[1]);
                            await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                            using (MuxTuiApp app = new MuxTuiApp(backend, manager, "demo", ApprovalPolicyEnum.AutoApprove))
                            {
                                app.Start();
                                open(app);
                                app.RenderOnce();
                                foreach (string region in new[] { "transcript", "footer", "sidebar", "composer" })
                                {
                                    app.RenderRegion(region, size[0], size[1]);
                                }

                                MuxAssert.IsTrue(backend.PeekOutput().Length > 0, locale + " " + size[0] + "x" + size[1] + " emitted a frame");
                            }
                        }
                    }
                }).ConfigureAwait(false);
            });
        }

        private static async Task<string> FooterAsync(string locale)
        {
            string footer = String.Empty;
            await WithLocaleAsync(locale, async () =>
            {
                await using (JobManager manager = new JobManager(EchoRunner, maxConcurrency: 1))
                using (MuxTuiApp app = new MuxTuiApp(new HeadlessBackend(120, 30), manager, "demo", ApprovalPolicyEnum.AutoApprove))
                {
                    footer = app.RenderRegion("footer", 120, 2) + app.RenderRegion("transcript", 120, 10);
                }
            }).ConfigureAwait(false);
            return footer;
        }

        private static async Task WithLocaleAsync(string locale, Func<Task> body)
        {
            string previous = Loc.LocaleCode;
            string config = Path.Combine(Path.GetTempPath(), "mux_pseudo_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(config);
            Loc.SetLocale(locale);
            try
            {
                using IDisposable scope = SettingsLoader.PushConfigDirectoryOverride(config);
                await body().ConfigureAwait(false);
            }
            finally
            {
                Loc.SetLocale(previous);
                try
                {
                    Directory.Delete(config, true);
                }
                catch (IOException)
                {
                }
            }
        }

        private static async IAsyncEnumerable<AgentEvent> EchoRunner(Job job, string prompt, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield return new AssistantTextEvent { Text = "Echo: " + prompt };
        }
    }
}
