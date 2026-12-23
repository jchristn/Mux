namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.McpImport;
    using Mux.Core.Settings;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Imports MCP servers from other tools (Claude Desktop, Claude Code, Cursor, VS Code, Codex, Gemini CLI):
    /// <c>GET /v3.0/api/mcp/import/candidates</c> lists what they have configured, and <c>POST /v3.0/api/mcp/import</c>
    /// imports the selected servers into <c>mcp-servers.json</c> and remembers the answers. Literal secrets are never
    /// returned, and are copied only for the servers named in <c>includeSecrets</c>.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class McpImportRoutes
    {
        #region Internal-Members

        /// <summary>
        /// Builds the scan environment from the project directory. Tests replace it to scan fixture directories; the
        /// default is the server process's own environment.
        /// </summary>
        internal static Func<string?, McpImportEnvironment> EnvironmentFactory { get; set; } = McpImportEnvironment.FromCurrentProcess;

        #endregion

        #region Public-Methods

        /// <summary>Register routes.</summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.Add(HttpMethod.GET, "/v3.0/api/mcp/import/candidates", RouteOperationEnum.Read, Documentation.McpApiDoc.ImportCandidates, CandidatesAsync);
            routes.Add(HttpMethod.POST, "/v3.0/api/mcp/import", RouteOperationEnum.Write, Documentation.McpApiDoc.Import, ImportAsync);
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Projects a candidate for a client: the server's auth secret is masked and no literal secret is included.
        /// </summary>
        /// <param name="candidate">The candidate. Must not be null.</param>
        /// <returns>The projection. Never null.</returns>
        internal static McpImportCandidateDto ToDto(McpImportCandidate candidate)
        {
            return new McpImportCandidateDto
            {
                Id = candidate.Id,
                Source = candidate.SourceId,
                SourceName = candidate.SourceName,
                Scope = candidate.ScopeName,
                SourceKey = candidate.SourceKey,
                Path = candidate.Path,
                Name = candidate.Name,
                Status = candidate.StatusName,
                ReasonCode = candidate.ReasonCode,
                Reason = candidate.Reason,
                Importable = candidate.Importable,
                Warnings = new List<string>(candidate.Warnings),
                Secrets = candidate.Secrets.Select(s => new McpImportSecret { Field = s.Field, Key = s.Key, Reference = s.Reference }).ToList(),
                Server = McpRoutes.ToDto(candidate.Server)
            };
        }

        #endregion

        #region Private-Methods

        private static async Task CandidatesAsync(HttpContextBase ctx)
        {
            string? project = ProjectDirectory(Api.DecodedQuery(ctx, "projectDirectory"), "projectDirectory");
            McpImportService service = Service(project);
            McpImportScanResult scan = await service.ScanAsync(ctx.Token).ConfigureAwait(false);
            McpImportCandidatesResponseDto response = new McpImportCandidatesResponseDto
            {
                ProjectDirectory = project,
                Sources = scan.Sources,
                Candidates = scan.Candidates.Select(ToDto).ToList()
            };
            await Api.OkAsync(ctx, response).ConfigureAwait(false);
        }

        private static async Task ImportAsync(HttpContextBase ctx)
        {
            McpImportRequestDto payload = Api.ReadJson<McpImportRequestDto>(ctx);
            string? project = ProjectDirectory(payload.ProjectDirectory, "projectDirectory");
            McpImportRequest request = new McpImportRequest
            {
                Sources = Clean(payload.Sources),
                CandidateIds = Clean(payload.Candidates),
                IncludeSecrets = Clean(payload.IncludeSecrets),
                Decline = Clean(payload.Decline),
                DryRun = payload.DryRun ?? false,
                Remember = payload.Remember ?? true
            };
            if (request.Sources.Count == 0 && request.CandidateIds.Count == 0 && request.Decline.Count == 0)
            {
                throw InvalidInputException.ForField("sources", "Required", "Name at least one source in sources, a server in candidates, or a source to decline.");
            }

            McpImportResult result;
            try
            {
                result = await Service(project).ImportAsync(request, ctx.Token).ConfigureAwait(false);
            }
            catch (ArgumentException ex)
            {
                throw InvalidInputException.ForField(ex.ParamName == "request" ? "candidates" : "sources", "Invalid", ex.Message);
            }

            McpImportResponseDto response = new McpImportResponseDto
            {
                DryRun = result.DryRun,
                Imported = result.Imported.Select(ToDto).ToList(),
                Skipped = result.Skipped.Select(ToDto).ToList(),
                Declined = result.Declined,
                Errors = result.Errors
            };
            await Api.OkAsync(ctx, response).ConfigureAwait(false);
        }

        private static McpImportService Service(string? project)
        {
            return new McpImportService(SettingsLoader.GetConfigDirectory(), EnvironmentFactory(project), null, EndpointChangeOriginEnum.Rest);
        }

        private static string? ProjectDirectory(string? value, string field)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string trimmed = value!.Trim();
            if (!Path.IsPathFullyQualified(trimmed)) throw InvalidInputException.ForField(field, "Invalid", "The project directory must be an absolute path.");
            if (!Directory.Exists(trimmed)) throw InvalidInputException.ForField(field, "Invalid", "The project directory '" + trimmed + "' does not exist.");
            return Path.GetFullPath(trimmed);
        }

        private static List<string> Clean(List<string>? values)
        {
            return (values ?? new List<string>()).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).ToList();
        }

        #endregion
    }
}
