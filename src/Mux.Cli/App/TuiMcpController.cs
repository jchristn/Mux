namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.McpImport;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Localization;
    using TUIKit.Modals;

    /// <summary>
    /// The MCP server manager of the interactive shell.
    /// </summary>
    internal sealed class TuiMcpController
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiMcpController"/> class.
        /// </summary>
        /// <param name="shell">The shell that hosts the terminal session. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiMcpController(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Builds the service behind "Import from other tools", or null for the active configuration and this process's
        /// environment. Tests set it to scan fixture directories.
        /// </summary>
        internal Func<McpImportService>? ImportServiceFactory { get; set; }

        /// <summary>
        /// Opens the MCP server manager.
        /// </summary>
        internal void OpenMcpModal()
        {
            List<McpServerConfig> servers = LoadMcpServersSafe();
            Dictionary<string, McpServerStatus> statusByName = new Dictionary<string, McpServerStatus>(StringComparer.OrdinalIgnoreCase);
            if (_Context.McpRuntime != null)
            {
                foreach (McpServerStatus status in _Context.McpRuntime.GetStatus())
                {
                    statusByName[status.Name] = status;
                }
            }

            List<string> options = new List<string>();
            List<McpMenuAction> actions = new List<McpMenuAction>();

            foreach (McpServerConfig server in servers)
            {
                string detail = server.Transport == McpTransportTypeEnum.Http
                    ? server.Url
                    : server.Command;

                // Prefix each server with a connectivity glyph and append its live status when known.
                string glyph = "·";
                string state = string.Empty;
                if (_Context.McpRuntime != null)
                {
                    if (statusByName.TryGetValue(server.Name, out McpServerStatus? status) && status.Connected)
                    {
                        glyph = "●";
                        state = " · " + Loc.Plural("tui.mcp.online", status.ToolCount);
                    }
                    else
                    {
                        glyph = "○";
                        string? cause = statusByName.TryGetValue(server.Name, out McpServerStatus? failed) ? TuiPresentation.FirstLine(failed.Error) : null;
                        state = " · " + (string.IsNullOrEmpty(cause) ? Loc.T("tui.mcp.offline") : Loc.T("tui.mcp.offlineCause", TuiPresentation.Truncate(TuiPresentation.StripServerPrefix(cause!), 48)));
                    }
                }

                options.Add($"{glyph} {server.Name}  ({server.Transport} · {detail}{state})");
                actions.Add(McpMenuAction.Edit);
            }

            // A blank separator row sets the configured servers apart from the management actions below.
            if (servers.Count > 0)
            {
                options.Add(string.Empty);
                actions.Add(McpMenuAction.None);
            }

            // Remember the add/remove row indices so '+'/'-' can jump straight to them (the row prefixes
            // advertise those keys, so a bare keypress must work, not only Enter on the row).
            Dictionary<char, int> hotkeys = new Dictionary<char, int>();
            hotkeys['+'] = options.Count;
            options.Add(Loc.T("tui.mcp.menuAdd"));
            actions.Add(McpMenuAction.Add);
            if (servers.Count > 0)
            {
                hotkeys['-'] = options.Count;
                options.Add(Loc.T("tui.mcp.menuRemove"));
                actions.Add(McpMenuAction.Remove);
            }

            hotkeys['i'] = options.Count;
            options.Add(Loc.T("tui.mcp.menuImport"));
            actions.Add(McpMenuAction.Import);

            bool anyErrors = false;
            foreach (McpServerStatus status in statusByName.Values)
            {
                if (!status.Connected && !string.IsNullOrWhiteSpace(status.Error)) anyErrors = true;
            }

            if (anyErrors)
            {
                hotkeys['?'] = options.Count;
                options.Add(Loc.T("tui.mcp.menuShowErrors"));
                actions.Add(McpMenuAction.Details);
            }

            // At least 25% wider than TUIKit's default select width (46) so server rows render with room, and
            // wider still when a server row (name, transport, status) needs it.
            string mcpTitle = Loc.T("tui.mcp.pickerTitle");
            int mcpModalWidth = Math.Max(58, WideSelectModal.FitWidth(mcpTitle, options));
            WideSelectModal modal = new WideSelectModal(mcpTitle, options, mcpModalWidth, hotkeys);
            _Shell.App.Modals.Push(modal);
            _ = ResolveMcpModalAsync(modal, servers, actions);
        }

        /// <summary>
        /// Adds a server, or saves an edit made in the server form: only the fields the form changed are written onto
        /// the server as it is now in <c>mcp-servers.json</c>, so servers and fields changed elsewhere are kept.
        /// </summary>
        /// <param name="original">The server as the form opened it (as loaded, with its id), or null to add.</param>
        /// <param name="server">The server as the form saved it.</param>
        internal void SaveMcpServer(McpServerConfig? original, McpServerConfig server)
        {
            try
            {
                McpServerMutations mutations = Mutations();
                if (original == null) mutations.Add(server);
                else mutations.Patch(original.Id ?? string.Empty, original, server);
                RefreshMcpRuntime();
                _Shell.WriteNotice(original == null
                    ? Loc.T("tui.mcp.saved", server.Name)
                    : Loc.T("tui.mcp.updated", server.Name));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.saveFailed", ex.Message));
            }
        }

        #endregion

        #region Private-Methods

        private async Task ResolveMcpModalAsync(WideSelectModal modal, List<McpServerConfig> servers, List<McpMenuAction> actions)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index < 0 || index >= actions.Count)
            {
                return;
            }

            switch (actions[index])
            {
                case McpMenuAction.Edit:
                    await EditMcpFormAsync(servers[index]).ConfigureAwait(false);
                    break;
                case McpMenuAction.Add:
                    await AddMcpFormAsync().ConfigureAwait(false);
                    break;
                case McpMenuAction.Remove:
                    await RemoveMcpAsync(servers).ConfigureAwait(false);
                    break;
                case McpMenuAction.Details:
                    WriteMcpErrorDetails();
                    break;
                case McpMenuAction.Import:
                    await new TuiMcpImportFlow(_Shell, ImportServiceFactory ?? TuiMcpImportFlow.DefaultFactory(_Context.HookWorkingDirectory), RefreshMcpRuntime)
                        .RunAsync(CancellationToken.None).ConfigureAwait(false);
                    break;
                case McpMenuAction.None:
                default:
                    break;
            }
        }

        // Writes the full connection diagnosis of every offline MCP server into the transcript.
        private void WriteMcpErrorDetails()
        {
            if (_Context.McpRuntime == null)
            {
                return;
            }

            bool any = false;
            foreach (McpServerStatus status in _Context.McpRuntime.GetStatus())
            {
                if (status.Connected || string.IsNullOrWhiteSpace(status.Error))
                {
                    continue;
                }

                any = true;
                _Shell.WriteNotice(Loc.T("tui.mcp.errorHeader", status.Name));
                _Shell.WriteNotice(status.Error!);
            }

            if (!any)
            {
                _Shell.WriteNotice(Loc.T("tui.mcp.noErrors"));
            }
        }

        private async Task AddMcpFormAsync()
        {
            McpServerFormModal modal = new McpServerFormModal(Loc.T("tui.mcp.addTitle"));
            _Shell.App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is McpServerConfig server)
            {
                SaveMcpServer(null, server);
            }
        }

        private async Task EditMcpFormAsync(McpServerConfig original)
        {
            McpServerFormModal modal = new McpServerFormModal(Loc.T("tui.endpoints.editTitle", original.Name), original);
            _Shell.App.Modals.Push(modal);
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is McpServerConfig edited)
            {
                SaveMcpServer(original, edited);
            }
        }

        private void RefreshMcpRuntime()
        {
            // Apply the new configuration to the live session: reconnect servers and rediscover tools so the
            // change takes effect on the next turn without a restart. Null when MCP is not wired (e.g. tests).
            _Context.McpServersSnapshot = TuiConfigWatch.McpServersSnapshot();
            _Context.McpRuntime?.RequestRefresh();
        }

        private async Task RemoveMcpAsync(List<McpServerConfig> servers)
        {
            List<string> names = new List<string>();
            foreach (McpServerConfig server in servers)
            {
                names.Add(server.Name);
            }

            WideSelectModal pick = WideSelectModal.Fit(Loc.T("tui.mcp.removeWhich"), names);
            _Shell.App.Modals.Push(pick);
            object? pickResult = await pick.Completion.ConfigureAwait(false);
            int pickIndex = pickResult is int p ? p : -1;
            if (pickIndex < 0 || pickIndex >= servers.Count)
            {
                return;
            }

            McpServerConfig chosen = servers[pickIndex];
            string name = chosen.Name;
            MessageModal confirm = new MessageModal(Loc.T("tui.mcp.removeTitle"), Loc.T("tui.endpoints.removeConfirm", name), new List<string> { Loc.T("tui.endpoints.remove"), Loc.T("tui.endpoints.cancel") });
            _Shell.App.Modals.Push(confirm);
            object? confirmResult = await confirm.Completion.ConfigureAwait(false);
            if (!(confirmResult is int c) || c != 0)
            {
                return;
            }

            try
            {
                Mutations().Delete(chosen.Id ?? string.Empty);
                RefreshMcpRuntime();
                _Shell.WriteNotice(Loc.T("tui.mcp.removed", name));
            }
            catch (Exception ex)
            {
                _Shell.WriteNotice(Loc.T("tui.endpoints.removeFailed", ex.Message));
            }
        }

        private static McpServerMutations Mutations()
        {
            return new McpServerMutations(SettingsLoader.GetConfigDirectory(), EndpointChangeOriginEnum.Local);
        }

        // For display only: never save a list read here.
        private static List<McpServerConfig> LoadMcpServersSafe()
        {
            try
            {
                return SettingsLoader.LoadMcpServers();
            }
            catch (Exception)
            {
                return new List<McpServerConfig>();
            }
        }

        #endregion
    }
}
