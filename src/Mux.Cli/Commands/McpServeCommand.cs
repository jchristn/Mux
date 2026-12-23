namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.McpServer;
    using Mux.Core.Models;
    using Mux.Core.Processes;
    using Mux.Core.Sessions;
    using Mux.Core.Settings;
    using Mux.Core.Skills;
    using Mux.Localization;
    using Voltaic.Mcp;

    /// <summary>
    /// Implements <c>mux mcp serve</c>: exposes mux to other agents and editors as an MCP server, over stdio (the
    /// default, for clients that launch it) or Streamable HTTP (<c>--http &lt;port&gt;</c>). Status lines go to stderr;
    /// stdout carries only the protocol.
    /// </summary>
    public sealed class McpServeCommand
    {
        #region Public-Members

        /// <summary>The usage text.</summary>
        public static string Usage
        {
            get { return Loc.T("cli.mcp.usage"); }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Parses the arguments after <c>mcp</c> into options.
        /// </summary>
        /// <param name="args">The arguments after the <c>mcp</c> verb, starting with <c>serve</c>.</param>
        /// <param name="parsed">The parsed options, or null on error.</param>
        /// <param name="error">Why parsing failed, or empty.</param>
        /// <returns>True when the arguments are valid.</returns>
        public static bool TryParse(string[] args, out McpServeArguments? parsed, out string error)
        {
            parsed = null;
            error = string.Empty;
            if (args == null || args.Length == 0 || !string.Equals(args[0], "serve", StringComparison.OrdinalIgnoreCase))
            {
                error = Usage;
                return false;
            }

            McpServeArguments result = new McpServeArguments();
            string? policy = null;
            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];
                string? Next()
                {
                    if (i + 1 >= args.Length) return null;
                    i++;
                    return args[i];
                }

                switch (arg)
                {
                    case "--http":
                        string? port = Next();
                        if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < 1 || value > 65535)
                        {
                            error = Loc.T("cli.mcp.httpNeedsPort");
                            return false;
                        }

                        result.HttpPort = value;
                        break;
                    case "--host":
                        result.Host = Next() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(result.Host)) { error = Loc.T("cli.mcp.hostNeedsName"); return false; }
                        break;
                    case "--api-key":
                        result.ApiKey = Next();
                        if (string.IsNullOrWhiteSpace(result.ApiKey)) { error = Loc.T("cli.mcp.apiKeyNeedsValue"); return false; }
                        break;
                    case "--allow-powershell":
                        result.AllowPowerShell = true;
                        break;
                    case "--powershell-path":
                        result.PowerShellPath = Next();
                        if (string.IsNullOrWhiteSpace(result.PowerShellPath)) { error = Loc.T("cli.mcp.powerShellPathNeedsPath"); return false; }
                        break;
                    case "--allow-bash":
                        result.AllowBash = true;
                        break;
                    case "--bash-path":
                        result.BashPath = Next();
                        if (string.IsNullOrWhiteSpace(result.BashPath)) { error = Loc.T("cli.mcp.bashPathNeedsPath"); return false; }
                        break;
                    case "--allow-skills":
                        result.AllowSkills = true;
                        break;
                    case "--log-messages":
                        result.LogMessages = true;
                        break;
                    case "--approval-policy":
                        policy = Next();
                        if (string.IsNullOrWhiteSpace(policy)) { error = Loc.T("cli.mcp.approvalPolicyNeedsValue"); return false; }
                        break;
                    case "--yolo":
                        policy = "auto";
                        break;
                    case "-e":
                    case "--endpoint":
                        result.Endpoint = Next();
                        if (string.IsNullOrWhiteSpace(result.Endpoint)) { error = Loc.T("cli.mcp.endpointNeedsName"); return false; }
                        break;
                    case "-w":
                    case "--working-directory":
                        string? directory = Next();
                        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) { error = Loc.T("cli.mcp.workingDirectoryNeedsDirectory"); return false; }
                        result.WorkingDirectory = Path.GetFullPath(directory);
                        break;
                    case "--config-dir":
                        Next();
                        break;
                    default:
                        error = Loc.T("cli.mcp.unknownOption", arg, Usage);
                        return false;
                }
            }

            try
            {
                result.MaxApprovalPolicy = MuxMcpTools.ResolvePolicy(policy, ApprovalPolicyEnum.AutoApprove);
                if (policy == null) result.MaxApprovalPolicy = ApprovalPolicyEnum.Deny;
            }
            catch (McpToolException ex)
            {
                error = Loc.T("cli.mcp.approvalPolicyInvalid", ex.Message);
                return false;
            }

            parsed = result;
            return true;
        }

        /// <summary>
        /// Runs <c>mux mcp ...</c>.
        /// </summary>
        /// <param name="args">The arguments after <c>mcp</c>.</param>
        /// <param name="cancellationToken">Stops the server.</param>
        /// <returns>The exit code.</returns>
        public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
        {
            if (args.Length > 0 && string.Equals(args[0], "import", StringComparison.OrdinalIgnoreCase))
            {
                return await new McpImportCommand().RunAsync(args.Skip(1).ToArray(), cancellationToken).ConfigureAwait(false);
            }

            if (!TryParse(args, out McpServeArguments? parsed, out string error) || parsed == null)
            {
                Console.Error.WriteLine(error);
                return 2;
            }

            MuxSettings settings = SettingsLoader.LoadSettings();
            string configDirectory = SettingsLoader.GetConfigDirectory();
            string? apiKey = parsed.ApiKey ?? (string.IsNullOrWhiteSpace(settings.McpServeApiKey) ? null : settings.McpServeApiKey);
            MuxMcpServerOptions options = new MuxMcpServerOptions
            {
                ServerName = "mux",
                ServerVersion = Defaults.ProductVersion,
                AllowSkills = parsed.AllowSkills,
                AllowBash = parsed.AllowBash,
                BashPath = parsed.BashPath,
                AllowPowerShell = parsed.AllowPowerShell,
                PowerShellPath = parsed.PowerShellPath,
                LogMessages = parsed.LogMessages,
                MaxApprovalPolicy = parsed.MaxApprovalPolicy,
                DefaultEndpoint = parsed.Endpoint,
                DefaultWorkingDirectory = parsed.WorkingDirectory ?? Directory.GetCurrentDirectory(),
                SessionsDirectory = Path.Combine(configDirectory, "sessions")
            };

            SkillRuntime? skills = null;
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ConsoleCancelEventHandler onCancel = (object? sender, ConsoleCancelEventArgs e) => { e.Cancel = true; stop.Cancel(); };
            Console.CancelKeyPress += onCancel;
            try
            {
                if (settings.SkillsEnabled)
                {
                    skills = SkillRuntime.FromSettings(settings, () => { });
                    skills.Start();
                    await Task.WhenAny(skills.FirstRefreshCompleted, Task.Delay(TimeSpan.FromSeconds(10), stop.Token)).ConfigureAwait(false);
                }

                using BackgroundProcessRegistry processes = new BackgroundProcessRegistry(settings.BackgroundProcessMaxConcurrent, settings.BackgroundProcessOutputBytes);
                McpRunExecutor executor = new McpRunExecutor(configDirectory, skills, processes);
                MuxMcpTools tools = new MuxMcpTools(options, executor, () => SettingsLoader.LoadEndpoints(), new SessionStore(options.SessionsDirectory), skills);
                MuxMcpServerHost server = new MuxMcpServerHost(tools, options);

                Console.Error.WriteLine(Loc.T("cli.mcp.started", string.Join(", ", tools.ToolNames), PolicyName(options.MaxApprovalPolicy)));
                if (parsed.HttpPort.HasValue)
                {
                    string host = string.IsNullOrWhiteSpace(parsed.Host) ? "127.0.0.1" : parsed.Host;
                    if (!IsLoopback(host) && string.IsNullOrEmpty(apiKey))
                    {
                        Console.Error.WriteLine(Loc.T("cli.mcp.noApiKeyWarning", host));
                    }

                    string url = "http://" + host + ":" + parsed.HttpPort.Value + MuxMcpServerHost.HttpPath;
                    Console.Error.WriteLine(string.IsNullOrEmpty(apiKey) ? Loc.T("cli.mcp.listening", url) : Loc.T("cli.mcp.listeningWithKey", url));
                    await server.RunHttpAsync(host, parsed.HttpPort.Value, apiKey, stop.Token).ConfigureAwait(false);
                }
                else
                {
                    await server.RunStdioAsync(stop.Token).ConfigureAwait(false);
                }

                return 0;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(Loc.T("cli.mcp.failed", ex.Message));
                return 1;
            }
            finally
            {
                Console.CancelKeyPress -= onCancel;
                skills?.Dispose();
            }
        }

        #endregion

        #region Private-Methods

        private static bool IsLoopback(string host)
        {
            return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
                || host.StartsWith("127.", StringComparison.Ordinal)
                || host == "::1"
                || host == "[::1]";
        }

        private static string PolicyName(ApprovalPolicyEnum policy)
        {
            return policy switch
            {
                ApprovalPolicyEnum.AutoApprove => "auto",
                ApprovalPolicyEnum.AutoSafe => "auto-safe",
                _ => "deny"
            };
        }

        #endregion
    }
}
