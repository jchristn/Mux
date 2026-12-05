namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Cloud;
    using Mux.Core.Settings;
    using Mux.Core.Startup;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for the tray agent's menus (<see cref="AgentMenu"/>): the order of the tray's groups, the Help
    /// submenu and its links (Discord among them), the server and Mux Cloud lines, and the macOS application menu.
    /// </summary>
    public static class TrayMenuSuite
    {
        private const string SuiteId = "TrayMenu";

        /// <summary>
        /// Builds the tray-menu suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Tray agent menus: layout, Help links, server and Mux Cloud lines",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(SuiteId, "TrayLayout", "The tray lists version and server lines, the front ends, Mux Cloud, Settings, Help, About, and Quit in that order", (CancellationToken ct) =>
                    {
                        List<TrayMenuEntry> menu = AgentMenu.Tray("http://127.0.0.1:8710", null);
                        MuxAssert.AreEqual(
                            "Mux " + Defaults.ProductVersion + "|Server: 127.0.0.1:8710|-|Open Dashboard|Open Terminal|Open Desktop|-|Mux Cloud: Off|-|Settings…|-|Help|-|About Mux|Quit Mux",
                            Headers(menu),
                            "top-level order");
                        MuxAssert.IsFalse(menu[0].IsEnabled, "version line is a label");
                        MuxAssert.IsFalse(menu[1].IsEnabled, "server line is a label");
                        MuxAssert.AreEqual(TrayCommandEnum.Quit, menu[menu.Count - 1].Command, "Quit is last");
                        MuxAssert.AreEqual(TrayCommandEnum.About, menu[menu.Count - 2].Command, "About sits above Quit");
                        MuxAssert.AreEqual(TrayCommandEnum.Settings, menu.Single(e => e.Header == "Settings…").Command, "Settings command");
                        MuxAssert.AreEqual(TrayCommandEnum.MuxCloud, menu.Single(e => e.Header.StartsWith("Mux Cloud", StringComparison.Ordinal)).Command, "Mux Cloud command");
                        MuxAssert.IsFalse(menu.Any(e => e.Kind == TrayMenuEntryKindEnum.Separator && menu.IndexOf(e) > 0 && menu[menu.IndexOf(e) - 1].Kind == TrayMenuEntryKindEnum.Separator), "no doubled separators");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "HelpLinks", "Help opens the documentation, changelog, a new issue, and the Discord server, then the data folder and agent log", (CancellationToken ct) =>
                    {
                        TrayMenuEntry help = AgentMenu.Tray(null, null).Single(e => e.Kind == TrayMenuEntryKindEnum.Submenu);
                        MuxAssert.AreEqual("Help", help.Header, "submenu name");
                        MuxAssert.AreEqual(
                            "Documentation|Changelog|Report an Issue…|Join the Discord Server|-|Open Data Folder|Open Agent Log",
                            Headers(help.Children),
                            "Help order");
                        Dictionary<string, string> urls = help.Children
                            .Where(e => e.Command == TrayCommandEnum.OpenUrl)
                            .ToDictionary(e => e.Header, e => e.Argument);
                        MuxAssert.AreEqual("https://discord.gg/tRAN8HgvK5", urls["Join the Discord Server"], "Discord invitation");
                        MuxAssert.AreEqual(ProductLinks.DocumentationUrl, urls["Documentation"], "documentation");
                        MuxAssert.AreEqual(ProductLinks.ChangelogUrl, urls["Changelog"], "changelog");
                        MuxAssert.AreEqual(ProductLinks.NewIssueUrl, urls["Report an Issue…"], "new issue");
                        foreach (string url in urls.Values)
                            MuxAssert.IsTrue(url.StartsWith("https://", StringComparison.Ordinal), "https link: " + url);
                        MuxAssert.AreEqual(TrayCommandEnum.OpenDataFolder, help.Children.Single(e => e.Header == "Open Data Folder").Command, "data folder");
                        MuxAssert.AreEqual(TrayCommandEnum.OpenAgentLog, help.Children.Single(e => e.Header == "Open Agent Log").Command, "agent log");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "ServerLine", "The server line shows the loopback address and port, or that the server is not running", (CancellationToken ct) =>
                    {
                        MuxAssert.AreEqual("Server: 127.0.0.1:8710", AgentMenu.ServerLine("http://127.0.0.1:8710"), "base URL");
                        MuxAssert.AreEqual("Server: 127.0.0.1:9000", AgentMenu.ServerLine(" http://127.0.0.1:9000/ "), "trimmed, trailing slash");
                        MuxAssert.AreEqual("Server: not running", AgentMenu.ServerLine(null), "null");
                        MuxAssert.AreEqual("Server: not running", AgentMenu.ServerLine("  "), "blank");
                        MuxAssert.AreEqual("Server: not running", Headers(AgentMenu.Tray(null, null)).Split('|')[1], "tray without a server");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "CloudHeader", "The Mux Cloud item reads Off, Connect, or the state with the machine name when connected", (CancellationToken ct) =>
                    {
                        MuxAssert.AreEqual("Mux Cloud: Off", AgentMenu.CloudHeader(null), "no tunnel host");
                        MuxAssert.AreEqual("Connect to Mux Cloud…", AgentMenu.CloudHeader(new CloudStatus { State = CloudStateEnum.Disabled }), "not signed in");
                        CloudStatus connected = new CloudStatus { State = CloudStateEnum.Connected, MachineId = "mch_1", MachineName = "studio" };
                        MuxAssert.AreEqual("Mux Cloud: " + connected.StateLabel + " (studio)", AgentMenu.CloudHeader(connected), "connected");
                        CloudStatus reconnecting = new CloudStatus { State = CloudStateEnum.Reconnecting, MachineId = "mch_1", MachineName = "studio" };
                        MuxAssert.AreEqual("Mux Cloud: " + reconnecting.StateLabel, AgentMenu.CloudHeader(reconnecting), "name only when connected");
                        MuxAssert.AreEqual("Mux Cloud: " + connected.StateLabel + " (studio)", Headers(AgentMenu.Tray(null, connected)).Split('|')[7], "tray uses the header");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "ApplicationMenu", "The macOS application menu has About, the front ends, and the same Help submenu", (CancellationToken ct) =>
                    {
                        List<TrayMenuEntry> app = AgentMenu.Application();
                        MuxAssert.AreEqual("About Mux|-|Open Dashboard|Open Terminal|Open Desktop|-|Help", Headers(app), "application menu");
                        MuxAssert.AreEqual(Headers(AgentMenu.Help().Children), Headers(app[app.Count - 1].Children), "same Help");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "EntryFactories", "Entries reject null text, store a null argument as empty, and copy their children", (CancellationToken ct) =>
                    {
                        MuxAssert.AreEqual(String.Empty, TrayMenuEntry.Item("x", TrayCommandEnum.About, null).Argument, "null argument");
                        MuxAssert.IsFalse(TrayMenuEntry.Label("x").IsEnabled, "label disabled");
                        MuxAssert.AreEqual(TrayMenuEntryKindEnum.Separator, TrayMenuEntry.Separator().Kind, "separator");
                        List<TrayMenuEntry> children = new List<TrayMenuEntry> { TrayMenuEntry.Label("a") };
                        TrayMenuEntry submenu = TrayMenuEntry.Submenu("s", children);
                        children.Add(TrayMenuEntry.Label("b"));
                        MuxAssert.AreEqual(1, submenu.Children.Count, "children copied");
                        MuxAssert.Throws<ArgumentNullException>(() => TrayMenuEntry.Item(null!, TrayCommandEnum.About), "null header");
                        MuxAssert.Throws<ArgumentNullException>(() => TrayMenuEntry.Submenu("s", null!), "null children");
                        return Task.CompletedTask;
                    })
                });
        }

        private static string Headers(IEnumerable<TrayMenuEntry> entries)
        {
            return String.Join("|", entries.Select(e => e.Kind == TrayMenuEntryKindEnum.Separator ? "-" : e.Header));
        }
    }
}
