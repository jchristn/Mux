namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using Mux.Core.McpImport;
    using Mux.Core.Models;
    using Mux.Localization;

    /// <summary>
    /// Writes the text output of <c>mux mcp import</c>: what a scan found, per file, and what an import did.
    /// <para>Thread safety: not thread-safe; one per command run.</para>
    /// </summary>
    public sealed class McpImportPrinter
    {
        #region Private-Members

        private readonly TextWriter _Output;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportPrinter"/> class.
        /// </summary>
        /// <param name="output">Where to write. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is null.</exception>
        public McpImportPrinter(TextWriter output)
        {
            _Output = output ?? throw new ArgumentNullException(nameof(output));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Writes one file's findings: its header line, each server, and the remembered answer.
        /// </summary>
        /// <param name="report">The file. Must not be null.</param>
        /// <param name="candidates">The servers found in it. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public void WriteFile(McpImportSourceReport report, IReadOnlyList<McpImportCandidate> candidates)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            string title = report.Scope == McpImportScopeEnum.Project ? Loc.T("mcpImport.projectFile", report.SourceName) : report.SourceName;
            if (report.Error != null)
            {
                _Output.WriteLine(Loc.T("mcpImport.cli.sourceError", title, report.Path, report.Error));
                return;
            }

            _Output.WriteLine(Loc.T("mcpImport.cli.sourceHeader", title, report.Path, report.ImportableCount, report.ServerCount));
            foreach (McpImportCandidate candidate in candidates)
            {
                WriteCandidate(candidate);
            }

            if (report.Decision != null && report.DecidedUtc.HasValue)
            {
                string date = report.DecidedUtc.Value.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);
                _Output.WriteLine(report.Decision == "declined"
                    ? Loc.T("mcpImport.cli.decidedDeclined", date, report.SourceKey)
                    : Loc.T("mcpImport.cli.decidedAccepted", date, report.SourceKey));
            }
        }

        /// <summary>
        /// Writes one server: a <c>+</c> line when it can be imported, a <c>-</c> line with the reason when not, then its
        /// secrets and notes.
        /// </summary>
        /// <param name="candidate">The server. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="candidate"/> is null.</exception>
        public void WriteCandidate(McpImportCandidate candidate)
        {
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            if (candidate.Importable) _Output.WriteLine(Loc.T("mcpImport.cli.candidateNew", candidate.Name, Detail(candidate.Server)));
            else _Output.WriteLine(Loc.T("mcpImport.cli.candidateSkipped", candidate.Name, Reason(candidate)));
            if (candidate.Secrets.Count > 0)
            {
                _Output.WriteLine(Loc.T("mcpImport.cli.candidateSecrets", string.Join(", ", candidate.Secrets.Select(s => s.Key))));
            }

            foreach (string warning in candidate.Warnings)
            {
                _Output.WriteLine(Loc.T("mcpImport.cli.candidateWarning", warning));
            }
        }

        /// <summary>
        /// Writes what an import did: each server imported (or that would be), each skipped, each declined source, file
        /// errors, the environment variables to set, and a summary line.
        /// </summary>
        /// <param name="result">The import result. Must not be null.</param>
        /// <param name="secretsCopied">The ids of servers whose secrets were copied. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public void WriteResult(McpImportResult result, ISet<string> secretsCopied)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (secretsCopied == null) throw new ArgumentNullException(nameof(secretsCopied));
            foreach (McpImportCandidate candidate in result.Imported)
            {
                _Output.WriteLine(result.DryRun
                    ? Loc.T("mcpImport.cli.wouldImport", candidate.Name, candidate.SourceName)
                    : Loc.T("mcpImport.cli.imported", candidate.Name, candidate.SourceName));
                if (secretsCopied.Contains(candidate.Id)) continue;
                foreach (McpImportSecret secret in candidate.Secrets.Where(s => s.Reference.Length > 0))
                {
                    _Output.WriteLine(Loc.T("mcpImport.cli.setEnv", secret.Reference.Trim('$', '{', '}'), candidate.Name));
                }
            }

            foreach (McpImportCandidate candidate in result.Skipped)
            {
                _Output.WriteLine(Loc.T("mcpImport.cli.skipped", candidate.Name, Reason(candidate)));
            }

            foreach (string key in result.Declined)
            {
                _Output.WriteLine(Loc.T("mcpImport.cli.declined", key));
            }

            foreach (string error in result.Errors)
            {
                _Output.WriteLine(Loc.T("mcpImport.cli.fileError", error));
            }

            _Output.WriteLine(result.DryRun
                ? Loc.T("mcpImport.cli.summaryDryRun", result.Imported.Count, result.Skipped.Count)
                : Loc.T("mcpImport.cli.summary", result.Imported.Count, result.Skipped.Count));
        }

        /// <summary>
        /// The localized reason a candidate is skipped, falling back to its English reason for an unknown code.
        /// </summary>
        /// <param name="candidate">The candidate. Must not be null.</param>
        /// <returns>The reason. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="candidate"/> is null.</exception>
        public static string Reason(McpImportCandidate candidate)
        {
            return McpImportText.Reason(candidate, Loc.T);
        }

        /// <summary>
        /// A one-line description of a server: its command and arguments, or its URL.
        /// </summary>
        /// <param name="server">The server. Must not be null.</param>
        /// <returns>The description. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="server"/> is null.</exception>
        public static string Detail(McpServerConfig server)
        {
            return McpImportText.Detail(server);
        }

        #endregion
    }
}
