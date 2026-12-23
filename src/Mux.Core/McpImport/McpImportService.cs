namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Enums;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Finds the MCP servers other tools have configured and imports the ones the user picks into
    /// <c>mcp-servers.json</c>. A scan only reads files when asked; nothing is imported or remembered without a request
    /// that names its sources. Project files are imported only when named explicitly. Literal secrets are replaced by
    /// environment references unless the request lists the server in <see cref="McpImportRequest.IncludeSecrets"/>.
    /// <para>Thread safety: safe to call concurrently; saves go through <see cref="McpServerMutations"/>, which serializes
    /// writes.</para>
    /// </summary>
    public sealed class McpImportService
    {
        #region Public-Members

        /// <summary>
        /// The longest configuration file a scan reads, in bytes. Larger files are reported as errors. Default 4 MiB;
        /// range 1 KiB to 64 MiB.
        /// </summary>
        public long MaxFileBytes
        {
            get => _MaxFileBytes;
            set => _MaxFileBytes = Math.Clamp(value, 1024L, 64L * 1024 * 1024);
        }

        /// <summary>
        /// The sources this service scans. Never null.
        /// </summary>
        public McpImportSourceRegistry Registry { get; }

        /// <summary>
        /// The directories this service scans. Never null.
        /// </summary>
        public McpImportEnvironment Environment { get; }

        #endregion

        #region Private-Members

        private readonly string _ConfigDirectory;
        private readonly EndpointChangeOriginEnum _Origin;
        private long _MaxFileBytes = 4L * 1024 * 1024;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportService"/> class.
        /// </summary>
        /// <param name="configDirectory">The mux configuration directory. Must not be null or blank.</param>
        /// <param name="environment">The directories to scan. Must not be null.</param>
        /// <param name="registry">The sources, or null for <see cref="McpImportSourceRegistry.CreateDefault"/>.</param>
        /// <param name="origin">Who is making the change, recorded on the saved servers. Defaults to local.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="configDirectory"/> is blank.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="environment"/> is null.</exception>
        public McpImportService(string configDirectory, McpImportEnvironment environment, McpImportSourceRegistry? registry = null, EndpointChangeOriginEnum origin = EndpointChangeOriginEnum.Local)
        {
            if (string.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("The configuration directory is required.", nameof(configDirectory));
            _ConfigDirectory = configDirectory;
            Environment = environment ?? throw new ArgumentNullException(nameof(environment));
            Registry = registry ?? McpImportSourceRegistry.CreateDefault();
            _Origin = origin;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Reads every known configuration file and lists the servers they define, marking duplicates of what mux already
        /// has (by name, or by command and arguments, or by URL) and of earlier sources in the same scan. Changes nothing.
        /// </summary>
        /// <param name="token">Cancels the scan.</param>
        /// <returns>The scan. Never null. A file that cannot be read or parsed is reported, never thrown.</returns>
        public async Task<McpImportScanResult> ScanAsync(CancellationToken token)
        {
            List<McpServerConfig> existing = await new McpServerStore(_ConfigDirectory).LoadAsync(token).ConfigureAwait(false);
            List<McpImportConsentEntry> decisions = await new McpImportConsentStore(_ConfigDirectory).LoadAsync(token).ConfigureAwait(false);
            McpImportScanResult result = new McpImportScanResult();
            foreach (IMcpImportSource source in Registry.Sources)
            {
                foreach (McpImportLocation location in source.GetLocations(Environment))
                {
                    token.ThrowIfCancellationRequested();
                    McpImportSourceReport report = new McpImportSourceReport
                    {
                        SourceId = source.Id,
                        SourceName = source.DisplayName,
                        Scope = location.Scope,
                        Path = location.Path,
                        Location = location
                    };
                    McpImportConsentEntry? decision = McpImportConsentStore.Find(decisions, location);
                    if (decision != null)
                    {
                        report.Decision = decision.DecisionValue == McpImportDecisionEnum.Accepted ? "accepted" : "declined";
                        report.DecidedUtc = decision.DecidedUtc;
                    }

                    result.Sources.Add(report);
                    List<McpImportCandidate> found = await ReadLocationAsync(source, location, report, token).ConfigureAwait(false);
                    result.Candidates.AddRange(found);
                }
            }

            MarkDuplicates(result.Candidates, existing);
            foreach (McpImportSourceReport report in result.Sources)
            {
                List<McpImportCandidate> mine = result.Candidates.Where(c => c.SourceKey == report.SourceKey && c.Path == report.Path).ToList();
                report.ServerCount = mine.Count;
                report.ImportableCount = mine.Count(c => c.Importable);
            }

            return result;
        }

        /// <summary>
        /// Imports the servers a request selects and remembers the user's answers.
        /// </summary>
        /// <param name="request">What to import. Must not be null.</param>
        /// <param name="token">Cancels the import.</param>
        /// <returns>What was imported, skipped, and declined. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when a selector names no known source or a candidate id is unknown.</exception>
        public async Task<McpImportResult> ImportAsync(McpImportRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ValidateSelectors(request.Sources, nameof(request.Sources));
            ValidateSelectors(request.Decline, nameof(request.Decline));
            McpImportScanResult scan = await ScanAsync(token).ConfigureAwait(false);
            foreach (string id in request.CandidateIds)
            {
                if (!scan.Candidates.Any(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("No server found has the id '" + id + "'. List them with a scan first.", nameof(request));
                }
            }

            HashSet<string> wantedIds = new HashSet<string>(request.CandidateIds, StringComparer.OrdinalIgnoreCase);
            HashSet<string> withSecrets = new HashSet<string>(request.IncludeSecrets, StringComparer.OrdinalIgnoreCase);
            List<McpImportCandidate> selected = scan.Candidates
                .Where(c => wantedIds.Count > 0 ? wantedIds.Contains(c.Id) : request.Sources.Any(s => McpImportKeys.Matches(s, c.SourceId, c.Scope)))
                .ToList();

            McpImportResult result = new McpImportResult { DryRun = request.DryRun };
            List<McpImportSourceReport> selectedFiles = scan.Sources
                .Where(r => r.Exists && (wantedIds.Count > 0 ? selected.Any(c => c.Path == r.Path && c.SourceId == r.SourceId) : request.Sources.Any(s => McpImportKeys.Matches(s, r.SourceId, r.Scope))))
                .ToList();
            foreach (McpImportSourceReport file in selectedFiles.Where(f => f.Error != null))
            {
                result.Errors.Add(file.Path + ": " + file.Error);
            }

            McpServerMutations mutations = new McpServerMutations(new McpServerStore(_ConfigDirectory), _Origin);
            foreach (McpImportCandidate candidate in selected)
            {
                token.ThrowIfCancellationRequested();
                if (!candidate.Importable)
                {
                    result.Skipped.Add(candidate);
                    continue;
                }

                if (!request.DryRun)
                {
                    McpServerConfig server = withSecrets.Contains(candidate.Id) ? candidate.ServerWithSecrets : candidate.Server;
                    try
                    {
                        await mutations.AddAsync(server, token).ConfigureAwait(false);
                    }
                    catch (ConfigRecordConflictException)
                    {
                        candidate.Skip(McpImportCandidateStatusEnum.Duplicate, McpImportReasonCodes.DuplicateName, "mux already has a server named '" + candidate.Name + "'.");
                        result.Skipped.Add(candidate);
                        continue;
                    }
                }

                result.Imported.Add(candidate);
            }

            List<McpImportLocation> declined = scan.Sources
                .Where(r => r.Exists && r.Location != null && request.Decline.Any(s => McpImportKeys.Matches(s, r.SourceId, r.Scope)))
                .Select(r => r.Location!)
                .ToList();
            result.Declined = declined.Select(l => l.SourceKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (!request.DryRun && request.Remember)
            {
                McpImportConsentStore consent = new McpImportConsentStore(_ConfigDirectory);
                List<McpImportLocation> accepted = selectedFiles.Where(r => r.Location != null && r.Error == null).Select(r => r.Location!).ToList();
                await consent.RecordAsync(accepted, McpImportDecisionEnum.Accepted, token).ConfigureAwait(false);
                await consent.RecordAsync(declined, McpImportDecisionEnum.Declined, token).ConfigureAwait(false);
            }

            return result;
        }

        #endregion

        #region Private-Methods

        private async Task<List<McpImportCandidate>> ReadLocationAsync(IMcpImportSource source, McpImportLocation location, McpImportSourceReport report, CancellationToken token)
        {
            List<McpImportCandidate> candidates = new List<McpImportCandidate>();
            if (!File.Exists(location.Path)) return candidates;
            report.Exists = true;
            try
            {
                long length = new FileInfo(location.Path).Length;
                if (length > _MaxFileBytes)
                {
                    report.Error = "The file is " + length + " bytes, more than the " + _MaxFileBytes + "-byte limit.";
                    return candidates;
                }

                string content = await AtomicFile.ReadAllTextSharedAsync(location.Path, token).ConfigureAwait(false);
                foreach (McpImportRawServer raw in source.Read(content, location, Environment))
                {
                    candidates.Add(McpImportServerMapper.Map(raw, source, location, Environment));
                }
            }
            catch (McpImportFormatException ex)
            {
                report.Error = ex.Message;
            }
            catch (IOException ex)
            {
                report.Error = "The file could not be read: " + ex.Message;
            }
            catch (UnauthorizedAccessException ex)
            {
                report.Error = "The file could not be read: " + ex.Message;
            }

            return candidates;
        }

        private static void MarkDuplicates(List<McpImportCandidate> candidates, List<McpServerConfig> existing)
        {
            HashSet<string> existingNames = new HashSet<string>(existing.Select(s => s.Name.Trim()), StringComparer.OrdinalIgnoreCase);
            HashSet<string> existingSignatures = new HashSet<string>(existing.Select(McpImportServerMapper.Signature).Where(s => s.Length > 0), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, McpImportCandidate> seenNames = new Dictionary<string, McpImportCandidate>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, McpImportCandidate> seenSignatures = new Dictionary<string, McpImportCandidate>(StringComparer.OrdinalIgnoreCase);
            foreach (McpImportCandidate candidate in candidates)
            {
                if (!candidate.Importable) continue;
                string signature = McpImportServerMapper.Signature(candidate.ServerWithSecrets);
                if (existingNames.Contains(candidate.Name))
                {
                    candidate.Skip(McpImportCandidateStatusEnum.Duplicate, McpImportReasonCodes.DuplicateName, "mux already has a server named '" + candidate.Name + "'.");
                }
                else if (signature.Length > 0 && existingSignatures.Contains(signature))
                {
                    candidate.Skip(McpImportCandidateStatusEnum.Duplicate, McpImportReasonCodes.DuplicateDefinition, "mux already has a server that runs the same command or URL.");
                }
                else if (seenNames.TryGetValue(candidate.Name, out McpImportCandidate? earlierByName))
                {
                    candidate.Skip(McpImportCandidateStatusEnum.Duplicate, McpImportReasonCodes.DuplicateInScan, earlierByName.SourceName + " (" + earlierByName.Path + ") also has a server named '" + candidate.Name + "'.");
                }
                else if (signature.Length > 0 && seenSignatures.TryGetValue(signature, out McpImportCandidate? earlierBySignature))
                {
                    candidate.Skip(McpImportCandidateStatusEnum.Duplicate, McpImportReasonCodes.DuplicateInScan, earlierBySignature.SourceName + " already offers the same server as '" + earlierBySignature.Name + "'.");
                }
                else
                {
                    seenNames[candidate.Name] = candidate;
                    if (signature.Length > 0) seenSignatures[signature] = candidate;
                }
            }
        }

        private void ValidateSelectors(List<string> selectors, string name)
        {
            foreach (string selector in selectors)
            {
                string trimmed = (selector ?? string.Empty).Trim();
                int colon = trimmed.IndexOf(':');
                string id = colon < 0 ? trimmed : trimmed.Substring(0, colon);
                string scope = colon < 0 ? "user" : trimmed.Substring(colon + 1).Trim().ToLowerInvariant();
                if (Registry.Find(id) == null || (scope != "user" && scope != "project"))
                {
                    throw new ArgumentException("Unknown import source '" + selector + "'. Known sources: " + string.Join(", ", Registry.Sources.Select(s => s.Id)) + " (add :project for a project's file).", name);
                }
            }
        }

        #endregion
    }
}
