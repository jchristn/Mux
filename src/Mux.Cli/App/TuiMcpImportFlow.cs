namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.Commands;
    using Mux.Core.McpImport;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// The "Import from other tools" action of the <c>/mcp</c> manager: scans the MCP configuration of Claude Desktop,
    /// Claude Code, Cursor, VS Code, Codex, and Gemini CLI, offers one row per source with new servers (plus one row for
    /// everything new in the user's own files), and imports the chosen source with environment references in place of
    /// literal secrets. Choosing a row is the user's consent for that source, and it is remembered.
    /// <para>Thread safety: not thread-safe; runs on the shell's modal continuations.</para>
    /// </summary>
    internal sealed class TuiMcpImportFlow
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly Func<McpImportService> _ServiceFactory;
        private readonly Action _OnImported;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiMcpImportFlow"/> class.
        /// </summary>
        /// <param name="shell">The shell. Must not be null.</param>
        /// <param name="serviceFactory">Builds the import service. Must not be null.</param>
        /// <param name="onImported">Called after servers are saved, to reconnect MCP. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiMcpImportFlow(ITuiShell shell, Func<McpImportService> serviceFactory, Action onImported)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _ServiceFactory = serviceFactory ?? throw new ArgumentNullException(nameof(serviceFactory));
            _OnImported = onImported ?? throw new ArgumentNullException(nameof(onImported));
        }

        /// <summary>
        /// The service factory for a session in <paramref name="workingDirectory"/>: the active configuration directory
        /// and this process's environment, with the directory's project files.
        /// </summary>
        /// <param name="workingDirectory">The session's directory, or blank for the current directory.</param>
        /// <returns>The factory. Never null.</returns>
        internal static Func<McpImportService> DefaultFactory(string? workingDirectory)
        {
            return () => new McpImportService(
                SettingsLoader.GetConfigDirectory(),
                McpImportEnvironment.FromCurrentProcess(string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Scans, shows the source picker, and imports the chosen source.
        /// </summary>
        /// <param name="token">Cancels the scan and import.</param>
        /// <returns>A task that completes when the flow ends.</returns>
        internal async Task RunAsync(CancellationToken token)
        {
            McpImportService service;
            McpImportScanResult scan;
            try
            {
                service = _ServiceFactory();
                scan = await service.ScanAsync(token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                _Shell.WriteNotice(Loc.T("mcpImport.failed", ex.Message));
                return;
            }

            if (!scan.Sources.Any(s => s.Exists))
            {
                _Shell.WriteNotice(Loc.T("mcpImport.noneFound"));
                return;
            }

            List<List<string>> choices = new List<List<string>>();
            List<string> options = new List<string>();
            List<string> userKeys = new List<string>();
            foreach (IGrouping<string, McpImportSourceReport> group in scan.ExistingBySourceKey())
            {
                McpImportSourceReport first = group.First();
                List<McpImportCandidate> candidates = scan.Candidates.Where(c => string.Equals(c.SourceKey, group.Key, StringComparison.OrdinalIgnoreCase)).ToList();
                int importable = candidates.Count(c => c.Importable);
                string? error = group.Select(g => g.Error).FirstOrDefault(e => e != null);
                if (importable == 0)
                {
                    if (error != null) _Shell.WriteNotice(Loc.T("mcpImport.tui.unreadable", first.SourceName, first.Path, error));
                    continue;
                }

                string title = first.Scope == McpImportScopeEnum.Project ? Loc.T("mcpImport.projectFile", first.SourceName) : first.SourceName;
                options.Add(Loc.T("mcpImport.tui.sourceRow", title, string.Join(", ", candidates.Where(c => c.Importable).Select(c => c.Name)), first.Path));
                choices.Add(new List<string> { group.Key });
                if (first.Scope == McpImportScopeEnum.User) userKeys.Add(group.Key);
            }

            if (options.Count == 0)
            {
                _Shell.WriteNotice(Loc.T("mcpImport.nothingNew"));
                return;
            }

            if (userKeys.Count > 1)
            {
                options.Insert(0, Loc.T("mcpImport.tui.allRow", userKeys.Count));
                choices.Insert(0, userKeys);
            }

            WideSelectModal picker = WideSelectModal.Fit(Loc.T("mcpImport.tui.title"), options);
            _Shell.App.Modals.Push(picker);
            object? picked = await picker.Completion.ConfigureAwait(false);
            int index = picked is int value ? value : -1;
            if (index < 0 || index >= choices.Count) return;
            await ImportAsync(service, choices[index], token).ConfigureAwait(false);
        }

        #endregion

        #region Private-Methods

        private async Task ImportAsync(McpImportService service, List<string> sourceKeys, CancellationToken token)
        {
            McpImportResult result;
            try
            {
                result = await service.ImportAsync(new McpImportRequest { Sources = sourceKeys }, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ArgumentException)
            {
                _Shell.WriteNotice(Loc.T("mcpImport.failed", ex.Message));
                return;
            }

            foreach (McpImportCandidate candidate in result.Imported)
            {
                _Shell.WriteNotice(Loc.T("mcpImport.tui.imported", candidate.Name, candidate.SourceName));
                foreach (McpImportSecret secret in candidate.Secrets.Where(s => s.Reference.Length > 0))
                {
                    _Shell.WriteNotice(Loc.T("mcpImport.cli.setEnv", secret.Reference.Trim('$', '{', '}'), candidate.Name));
                }
            }

            foreach (McpImportCandidate candidate in result.Skipped)
            {
                _Shell.WriteNotice(Loc.T("mcpImport.cli.skipped", candidate.Name, McpImportPrinter.Reason(candidate)));
            }

            foreach (string error in result.Errors)
            {
                _Shell.WriteNotice(Loc.T("mcpImport.cli.fileError", error));
            }

            if (result.Imported.Count > 0) _OnImported();
            _Shell.WriteNotice(Loc.T("mcpImport.cli.summary", result.Imported.Count, result.Skipped.Count));
        }

        #endregion
    }
}
