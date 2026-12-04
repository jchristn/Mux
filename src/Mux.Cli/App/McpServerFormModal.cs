namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Localization;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Modals;
    using TUIKit.Widgets;

    /// <summary>
    /// A single modal form for creating or editing an MCP server. It hosts a <see cref="Form"/> whose
    /// fields change with the selected transport: <c>stdio</c> shows command / args / env, while
    /// <c>http</c> shows url / mcp path plus an authentication section (none / bearer token / API key).
    /// The fields for the other transport are never shown, so switching transports cannot leave stale
    /// values on screen. Tab or the arrow keys move between fields; Enter validates and returns a
    /// populated <see cref="McpServerConfig"/> (via <see cref="Modal.Completion"/>), and Escape cancels
    /// (returns null). Changing the transport or the auth type rebuilds the field list in place.
    /// </summary>
    public sealed class McpServerFormModal : Modal
    {
        #region Private-Members

        private const int PadX = 3;
        private const int PadY = 1;
        private const int ContentWidth = 46;

        // Fixed field indices used to restore focus to a selector after the form is rebuilt.
        private const int TransportFieldIndex = 1;
        private const int AuthFieldIndex = 4; // Name, Transport, URL, MCP path, Auth (http layout only).

        private static readonly string[] _Transports = { "stdio", "http" };
        private static readonly string[] _AuthTypes = { "none", "bearer", "apikey" };

        private readonly string _Title;
        private readonly TextField _Name;
        private readonly RadioGroup _Transport;
        private readonly TextField _Command;
        private readonly TextField _Args;
        private readonly TextField _Env;
        private readonly TextField _Url;
        private readonly TextField _McpPath;
        private readonly RadioGroup _AuthType;
        private readonly TextField _BearerToken;
        private readonly TextField _ApiKeyHeader;
        private readonly TextField _ApiKeyValue;

        private readonly ScrollingFormHost _Host;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpServerFormModal"/> class.
        /// </summary>
        /// <param name="title">The box title (for example "Add MCP server").</param>
        /// <param name="existing">An MCP server to pre-fill for editing, or null to start empty.</param>
        public McpServerFormModal(string title, McpServerConfig? existing = null)
        {
            _Title = title ?? Loc.T("tui.mcp.formTitle");

            _Name = new TextField();
            _Transport = new RadioGroup(_Transports);
            _Command = new TextField();
            _Args = new TextField();
            _Env = new TextField();
            _Url = new TextField();
            _McpPath = new TextField();
            _AuthType = new RadioGroup(_AuthTypes);
            _BearerToken = SecretFields.Create();
            _ApiKeyHeader = new TextField();
            _ApiKeyValue = SecretFields.Create();

            _ApiKeyHeader.Value = "X-API-Key";
            _McpPath.Value = "/mcp";

            if (existing != null)
            {
                _Name.Value = existing.Name;
                SelectRadio(_Transport, IndexOfTransport(existing.Transport));

                _Command.Value = existing.Command;
                _Args.Value = existing.Args != null ? string.Join(" ", existing.Args) : string.Empty;
                _Env.Value = FormatEnv(existing.Env);
                _Url.Value = existing.Url;
                _McpPath.Value = string.IsNullOrWhiteSpace(existing.McpPath) ? "/mcp" : existing.McpPath;

                McpAuthConfig auth = existing.Auth ?? new McpAuthConfig();
                SelectRadio(_AuthType, IndexOfAuthType(auth.Type));
                _BearerToken.Value = auth.BearerToken ?? string.Empty;
                _ApiKeyHeader.Value = string.IsNullOrWhiteSpace(auth.ApiKeyHeader) ? "X-API-Key" : auth.ApiKeyHeader;
                _ApiKeyValue.Value = auth.ApiKeyValue ?? string.Empty;
            }

            _Host = new ScrollingFormHost(BuildForm());
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            if (key.Code == KeyCode.Escape)
            {
                Close(null);
                return true;
            }

            if (key.Code == KeyCode.Enter && key.Modifiers == KeyModifiers.None)
            {
                Submit();
                return true;
            }

            int previousTransport = _Transport.SelectedIndex;
            int previousAuth = _AuthType.SelectedIndex;
            bool handled = _Host.Form.HandleKey(key);

            if (_Transport.SelectedIndex != previousTransport)
            {
                RebuildForm(TransportFieldIndex);
            }
            else if (_AuthType.SelectedIndex != previousAuth)
            {
                RebuildForm(AuthFieldIndex);
            }

            return handled;
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            // A pasted URL, command, or token goes to the focused text field; a paste over a selector is dropped.
            _Host.Form.HandlePaste(text);
            return true;
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            int previousTransport = _Transport.SelectedIndex;
            int previousAuth = _AuthType.SelectedIndex;
            _Host.HandleMouse(mouse);

            // Clicking the transport or auth selector changes which fields apply, so rebuild the form as the
            // keyboard path does.
            if (_Transport.SelectedIndex != previousTransport)
            {
                RebuildForm(TransportFieldIndex);
            }
            else if (_AuthType.SelectedIndex != previousAuth)
            {
                RebuildForm(AuthFieldIndex);
            }

            return true;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface)
        {
            if (surface == null) throw new ArgumentNullException(nameof(surface));

            int screenWidth = surface.Size.Width;
            int screenHeight = surface.Size.Height;

            int hintRows = 2; // blank + hint/error
            int contentWidth = Math.Max(8, Math.Min(ContentWidth, screenWidth - 2 - (2 * PadX)));
            int formHeight = _Host.MeasureHeight(contentWidth);
            int boxWidth = Math.Min(screenWidth, contentWidth + 2 + (2 * PadX));
            int maxContentHeight = Math.Max(1, screenHeight - hintRows - 2 - (2 * PadY));
            int boxHeight = Math.Min(screenHeight, Math.Min(formHeight, maxContentHeight) + hintRows + 2 + (2 * PadY));

            int boxX = Math.Max(0, (screenWidth - boxWidth) / 2);
            int boxY = Math.Max(0, (screenHeight - boxHeight) / 2);
            Rect box = new Rect(boxX, boxY, boxWidth, boxHeight);

            surface.Fill(box, Cell.Blank(CellStyle.Default));
            surface.DrawBox(box, CellStyle.Default.WithForeground(Color.FromPalette(8)), _Title);

            int contentX = boxX + 1 + PadX;
            int firstRow = boxY + 1 + PadY;
            int usableHeight = boxHeight - 2 - (2 * PadY) - hintRows;
            if (usableHeight < 1)
            {
                return;
            }

            // The host scrolls the form so the focused field, and any error under it, stays in view.
            _Host.Render(surface, new Rect(contentX, firstRow, contentWidth, usableHeight));

            int hintRow = boxY + boxHeight - 2;
            string? errors = _Host.ErrorSummary;
            if (errors != null)
            {
                surface.DrawText(contentX, hintRow, Trim(errors, contentWidth), CellStyle.Default.WithForeground(Color.FromPalette(9)));
            }
            else
            {
                string? reveal = SecretFields.Hint(_Host.Form.FocusedLeaf, "secret");
                string hint = reveal == null ? Loc.T("tui.mcp.formHint") : Loc.T("tui.endpoints.formHintSecret", reveal);
                surface.DrawText(contentX, hintRow, Trim(hint, contentWidth), CellStyle.Default.WithForeground(Color.FromPalette(8)));
            }
        }

        #endregion

        #region Private-Methods

        private Form BuildForm()
        {
            Form form = new Form();

            form.Add(Loc.T("tui.endpoints.name"), _Name, () => _Name.Value.Trim().Length == 0 ? Loc.T("tui.endpoints.nameRequired") : null);
            form.Add(Loc.T("tui.mcp.transport"), _Transport);

            if (ParseTransport(_Transport.SelectedOption) == McpTransportTypeEnum.Stdio)
            {
                form.Add(Loc.T("tui.mcp.command"), _Command, () => _Command.Value.Trim().Length == 0 ? Loc.T("tui.mcp.commandRequired") : null);
                form.Add(Loc.T("tui.mcp.args"), _Args);
                form.Add(Loc.T("tui.mcp.env"), _Env);
            }
            else
            {
                form.Add(Loc.T("tui.mcp.url"), _Url, () => _Url.Value.Trim().Length == 0 ? Loc.T("tui.mcp.urlRequired") : null);
                form.Add(Loc.T("tui.mcp.mcpPath"), _McpPath);
                form.Add(Loc.T("tui.mcp.auth"), _AuthType);

                switch (ParseAuthType(_AuthType.SelectedOption))
                {
                    case McpAuthTypeEnum.Bearer:
                        form.Add(Loc.T("tui.mcp.bearerToken"), _BearerToken, () => _BearerToken.Value.Trim().Length == 0 ? Loc.T("tui.mcp.bearerTokenRequired") : null);
                        break;

                    case McpAuthTypeEnum.ApiKey:
                        form.Add(Loc.T("tui.mcp.apiKeyHeader"), _ApiKeyHeader, () => _ApiKeyHeader.Value.Trim().Length == 0 ? Loc.T("tui.mcp.apiKeyHeaderRequired") : null);
                        form.Add(Loc.T("tui.mcp.apiKeyValue"), _ApiKeyValue, () => _ApiKeyValue.Value.Trim().Length == 0 ? Loc.T("tui.mcp.apiKeyValueRequired") : null);
                        break;

                    case McpAuthTypeEnum.None:
                    default:
                        break;
                }
            }

            form.SubmitRequested += (sender, e) => Complete();
            return form;
        }

        private void RebuildForm(int focusIndex)
        {
            Form form = BuildForm();
            _Host.Form = form;

            // A freshly built form focuses its first field; advance focus to the selector that changed
            // so the user can keep adjusting it and watch the dependent fields update.
            int target = Math.Min(focusIndex, form.FieldCount - 1);
            for (int i = 0; i < target; i++)
            {
                form.HandleKey(KeyEvent.Special(KeyCode.Tab));
            }
        }

        private void Submit()
        {
            // Submit validates every field, draws each error under its field, focuses the first invalid one,
            // and raises SubmitRequested (handled by Complete) only when the whole form is valid.
            _Host.Form.Submit();
        }

        private void Complete()
        {
            McpTransportTypeEnum transport = ParseTransport(_Transport.SelectedOption);

            McpServerConfig server = new McpServerConfig
            {
                Name = _Name.Value.Trim(),
                Transport = transport
            };

            if (transport == McpTransportTypeEnum.Stdio)
            {
                server.Command = _Command.Value.Trim();
                server.Args = ParseArgs(_Args.Value);
                server.Env = ParseEnv(_Env.Value);
            }
            else
            {
                server.Url = _Url.Value.Trim();
                server.McpPath = string.IsNullOrWhiteSpace(_McpPath.Value) ? "/mcp" : _McpPath.Value.Trim();
                server.Auth = BuildAuth();
            }

            Close(server);
        }

        private McpAuthConfig BuildAuth()
        {
            McpAuthTypeEnum type = ParseAuthType(_AuthType.SelectedOption);
            McpAuthConfig auth = new McpAuthConfig { Type = type };

            switch (type)
            {
                case McpAuthTypeEnum.Bearer:
                    auth.BearerToken = _BearerToken.Value.Trim();
                    break;

                case McpAuthTypeEnum.ApiKey:
                    auth.ApiKeyHeader = string.IsNullOrWhiteSpace(_ApiKeyHeader.Value) ? "X-API-Key" : _ApiKeyHeader.Value.Trim();
                    auth.ApiKeyValue = _ApiKeyValue.Value.Trim();
                    break;

                case McpAuthTypeEnum.None:
                default:
                    break;
            }

            return auth;
        }

        private static void SelectRadio(RadioGroup group, int targetIndex)
        {
            for (int i = 0; i < targetIndex; i++)
            {
                group.HandleKey(KeyEvent.Special(KeyCode.Down));
            }
        }

        private static int IndexOfTransport(McpTransportTypeEnum transport)
        {
            return transport == McpTransportTypeEnum.Http ? 1 : 0;
        }

        private static McpTransportTypeEnum ParseTransport(string transport)
        {
            return string.Equals(transport, "http", StringComparison.OrdinalIgnoreCase)
                ? McpTransportTypeEnum.Http
                : McpTransportTypeEnum.Stdio;
        }

        private static int IndexOfAuthType(McpAuthTypeEnum type)
        {
            return type switch
            {
                McpAuthTypeEnum.Bearer => 1,
                McpAuthTypeEnum.ApiKey => 2,
                _ => 0
            };
        }

        private static McpAuthTypeEnum ParseAuthType(string type)
        {
            if (string.Equals(type, "bearer", StringComparison.OrdinalIgnoreCase))
            {
                return McpAuthTypeEnum.Bearer;
            }

            if (string.Equals(type, "apikey", StringComparison.OrdinalIgnoreCase))
            {
                return McpAuthTypeEnum.ApiKey;
            }

            return McpAuthTypeEnum.None;
        }

        private static List<string> ParseArgs(string value)
        {
            List<string> args = new List<string>();
            if (string.IsNullOrWhiteSpace(value))
            {
                return args;
            }

            foreach (string token in value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                args.Add(token);
            }

            return args;
        }

        private static Dictionary<string, string> ParseEnv(string value)
        {
            Dictionary<string, string> env = new Dictionary<string, string>();
            if (string.IsNullOrWhiteSpace(value))
            {
                return env;
            }

            foreach (string pair in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = pair.IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                string key = pair.Substring(0, equals).Trim();
                string val = pair.Substring(equals + 1).Trim();
                if (key.Length > 0)
                {
                    env[key] = val;
                }
            }

            return env;
        }

        private static string FormatEnv(Dictionary<string, string>? env)
        {
            if (env == null || env.Count == 0)
            {
                return string.Empty;
            }

            List<string> pairs = new List<string>(env.Count);
            foreach (KeyValuePair<string, string> entry in env)
            {
                pairs.Add($"{entry.Key}={entry.Value}");
            }

            return string.Join(", ", pairs);
        }

        private static string Trim(string text, int width)
        {
            if (width <= 0)
            {
                return string.Empty;
            }

            return text.Length <= width ? text : text.Substring(0, Math.Max(0, width - 1)) + "…";
        }

        #endregion
    }
}
