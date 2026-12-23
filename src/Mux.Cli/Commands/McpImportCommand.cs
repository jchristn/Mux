namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.McpImport;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// Implements <c>mux mcp import</c>: finds the MCP servers Claude Desktop, Claude Code, Cursor, VS Code, Codex, and
    /// Gemini CLI have configured and imports the ones the user picks. In a terminal with no sources named it asks once
    /// per file (project files default to no) and once per server with literal secrets (default no); answers are
    /// remembered in <c>mcp-import.json</c>. With <c>--source</c> or <c>--all</c> it imports without asking about files.
    /// Without a terminal, or with <c>--output-format json</c>, it never prompts.
    /// <para>Thread safety: not thread-safe; one per run.</para>
    /// </summary>
    public sealed class McpImportCommand
    {
        #region Private-Members

        private readonly TextReader _Input;
        private readonly TextWriter _Output;
        private readonly TextWriter _Error;
        private readonly bool _Interactive;
        private readonly Func<string?, McpImportEnvironment> _EnvironmentFactory;
        private readonly string? _ConfigDirectory;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportCommand"/> class over the console.
        /// </summary>
        public McpImportCommand()
            : this(Console.In, Console.Out, Console.Error, !Console.IsInputRedirected && !Console.IsOutputRedirected, null, null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportCommand"/> class with explicit streams, for tests.
        /// </summary>
        /// <param name="input">Where answers are read. Must not be null.</param>
        /// <param name="output">Where results are written. Must not be null.</param>
        /// <param name="error">Where usage errors are written. Must not be null.</param>
        /// <param name="interactive">True to ask questions on <paramref name="input"/>.</param>
        /// <param name="environmentFactory">Builds the scan environment from the project directory, or null for the
        /// current process's.</param>
        /// <param name="configDirectory">The mux configuration directory, or null for the active one.</param>
        /// <exception cref="ArgumentNullException">Thrown when a stream is null.</exception>
        public McpImportCommand(TextReader input, TextWriter output, TextWriter error, bool interactive, Func<string?, McpImportEnvironment>? environmentFactory, string? configDirectory)
        {
            _Input = input ?? throw new ArgumentNullException(nameof(input));
            _Output = output ?? throw new ArgumentNullException(nameof(output));
            _Error = error ?? throw new ArgumentNullException(nameof(error));
            _Interactive = interactive;
            _EnvironmentFactory = environmentFactory ?? McpImportEnvironment.FromCurrentProcess;
            _ConfigDirectory = configDirectory;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Runs the verb.
        /// </summary>
        /// <param name="args">The arguments after <c>mux mcp import</c>. Must not be null.</param>
        /// <param name="cancellationToken">Cancels the run.</param>
        /// <returns>0 on success (including when nothing was found or imported), 1 when the import failed, 2 for invalid
        /// arguments.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is null.</exception>
        public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));
            if (!McpImportArguments.TryParse(args, out McpImportArguments parsed, out string error))
            {
                _Error.WriteLine(Loc.T("mcpImport.cli.unknownOption", error, Loc.T("mcpImport.cli.usage")));
                return 2;
            }

            string configDirectory = _ConfigDirectory ?? SettingsLoader.GetConfigDirectory();
            string project = string.IsNullOrWhiteSpace(parsed.WorkingDirectory) ? Directory.GetCurrentDirectory() : Path.GetFullPath(parsed.WorkingDirectory!);
            McpImportService service = new McpImportService(configDirectory, _EnvironmentFactory(project));
            try
            {
                if (parsed.Forget) return await ForgetAsync(configDirectory, parsed, service, cancellationToken).ConfigureAwait(false);
                McpImportScanResult scan = await service.ScanAsync(cancellationToken).ConfigureAwait(false);
                McpImportRequest request = BuildRequest(parsed, scan, out bool asked);
                bool named = request.Sources.Count > 0 || request.Decline.Count > 0;
                if (parsed.Json)
                {
                    if (!named || parsed.List)
                    {
                        _Output.WriteLine(StructuredOutputFormatter.FormatObject(new { success = true, sources = scan.Sources, candidates = scan.Candidates }));
                        return 0;
                    }

                    McpImportResult jsonResult = await service.ImportAsync(request, cancellationToken).ConfigureAwait(false);
                    _Output.WriteLine(StructuredOutputFormatter.FormatObject(new { success = true, dryRun = jsonResult.DryRun, imported = jsonResult.Imported, skipped = jsonResult.Skipped, declined = jsonResult.Declined, errors = jsonResult.Errors }));
                    return 0;
                }

                McpImportPrinter printer = new McpImportPrinter(_Output);
                if (!asked) PrintScan(printer, scan);
                if (parsed.List) return 0;
                if (!named)
                {
                    if (!scan.Candidates.Any(c => c.Importable)) _Output.WriteLine(Loc.T("mcpImport.nothingNew"));
                    else if (!_Interactive) _Output.WriteLine(Loc.T("mcpImport.cli.nonInteractive"));
                    return 0;
                }

                AskSecrets(request, scan, parsed);
                McpImportResult result = await service.ImportAsync(request, cancellationToken).ConfigureAwait(false);
                printer.WriteResult(result, new HashSet<string>(request.IncludeSecrets, StringComparer.OrdinalIgnoreCase));
                return 0;
            }
            catch (ArgumentException ex)
            {
                _Error.WriteLine(ex.Message);
                return 2;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                _Error.WriteLine(Loc.T("mcpImport.failed", ex.Message));
                return 1;
            }
        }

        #endregion

        #region Private-Methods

        private async Task<int> ForgetAsync(string configDirectory, McpImportArguments parsed, McpImportService service, CancellationToken token)
        {
            List<string> ids = parsed.Sources.Select(s => s.Split(':')[0].Trim()).Where(s => s.Length > 0).ToList();
            foreach (string id in ids)
            {
                if (service.Registry.Find(id) == null) throw new ArgumentException(Loc.T("mcpImport.cli.unknownSource", id, string.Join(", ", service.Registry.Sources.Select(s => s.Id))));
            }

            int removed = await new McpImportConsentStore(configDirectory).ForgetAsync(ids, token).ConfigureAwait(false);
            if (parsed.Json) _Output.WriteLine(StructuredOutputFormatter.FormatObject(new { success = true, forgotten = removed }));
            else _Output.WriteLine(Loc.T("mcpImport.cli.forgot", removed));
            return 0;
        }

        private void PrintScan(McpImportPrinter printer, McpImportScanResult scan)
        {
            List<McpImportSourceReport> existing = scan.Sources.Where(s => s.Exists).ToList();
            if (existing.Count == 0 || (!scan.Candidates.Any() && existing.All(s => s.Error == null)))
            {
                _Output.WriteLine(Loc.T("mcpImport.noneFound"));
                return;
            }

            foreach (McpImportSourceReport report in existing)
            {
                printer.WriteFile(report, scan.Candidates.Where(c => c.Path == report.Path && c.SourceId == report.SourceId).ToList());
            }
        }

        // Builds the request from the flags, and in a terminal with no sources named asks once per file group not yet
        // answered. Sets asked when the scan was printed while asking.
        private McpImportRequest BuildRequest(McpImportArguments parsed, McpImportScanResult scan, out bool asked)
        {
            asked = false;
            McpImportRequest request = new McpImportRequest { DryRun = parsed.DryRun };
            request.Sources.AddRange(parsed.Sources);
            if (parsed.All)
            {
                foreach (McpImportSourceReport report in scan.Sources.Where(r => r.Exists && r.ImportableCount > 0))
                {
                    if (report.Scope == McpImportScopeEnum.Project && !parsed.Project) continue;
                    if (!request.Sources.Contains(report.SourceKey, StringComparer.OrdinalIgnoreCase)) request.Sources.Add(report.SourceKey);
                }
            }

            if (request.Sources.Count > 0 || parsed.Json || parsed.List || !_Interactive) return request;

            McpImportPrinter printer = new McpImportPrinter(_Output);
            foreach (IGrouping<string, McpImportSourceReport> group in scan.ExistingBySourceKey())
            {
                List<McpImportSourceReport> files = group.ToList();
                List<McpImportCandidate> candidates = scan.Candidates.Where(c => string.Equals(c.SourceKey, group.Key, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (McpImportSourceReport file in files)
                {
                    printer.WriteFile(file, candidates.Where(c => c.Path == file.Path).ToList());
                }

                asked = true;
                int importable = candidates.Count(c => c.Importable);
                if (importable == 0 || files.All(f => f.Decision != null)) continue;
                McpImportSourceReport first = files[0];
                bool project = first.Scope == McpImportScopeEnum.Project;
                string question = project
                    ? Loc.T("mcpImport.cli.askProject", importable, first.SourceName)
                    : Loc.T("mcpImport.cli.askUser", importable, first.SourceName);
                if (Ask(question, !project)) request.Sources.Add(group.Key);
                else request.Decline.Add(group.Key);
            }

            return request;
        }

        private void AskSecrets(McpImportRequest request, McpImportScanResult scan, McpImportArguments parsed)
        {
            bool all = parsed.IncludeSecrets.Any(s => string.Equals(s, "all", StringComparison.OrdinalIgnoreCase));
            List<McpImportCandidate> selected = scan.Candidates
                .Where(c => c.Importable && c.Secrets.Count > 0 && request.Sources.Any(s => McpImportKeys.Matches(s, c.SourceId, c.Scope)))
                .ToList();
            foreach (McpImportCandidate candidate in selected)
            {
                bool named = all || parsed.IncludeSecrets.Contains(candidate.Id, StringComparer.OrdinalIgnoreCase) || parsed.IncludeSecrets.Contains(candidate.Name, StringComparer.OrdinalIgnoreCase);
                if (named || (_Interactive && !request.DryRun && Ask(Loc.T("mcpImport.cli.askSecrets", candidate.Name, string.Join(", ", candidate.Secrets.Select(s => s.Key))), false)))
                {
                    request.IncludeSecrets.Add(candidate.Id);
                }
            }
        }

        private bool Ask(string question, bool defaultYes)
        {
            _Output.Write(question);
            _Output.Flush();
            string? answer = _Input.ReadLine();
            if (answer == null) return false;
            string trimmed = answer.Trim();
            if (trimmed.Length == 0) return defaultYes;
            foreach (string word in Loc.T("mcpImport.cli.yesWords").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Concat(new string[] { "y", "yes" }))
            {
                if (string.Equals(trimmed, word, StringComparison.CurrentCultureIgnoreCase)) return true;
            }

            return false;
        }

        #endregion
    }
}
