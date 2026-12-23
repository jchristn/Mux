import type {
  McpImportCandidateDto,
  McpImportCandidatesResponseDto,
  McpImportRequestDto,
  McpImportSourceReport,
} from '../../api';

/** One file another tool keeps MCP servers in, with the servers mux found there. */
export interface McpImportGroup {
  report: McpImportSourceReport;
  candidates: McpImportCandidateDto[];
}

/** What the user picked: candidate ids to import, and the ids whose literal secrets to copy. */
export interface McpImportSelection {
  selected: Set<string>;
  secrets: Set<string>;
}

/**
 * Catalog keys of the skip reasons, by the server's stable `reasonCode` (listed so the i18n gate sees every key in
 * use). An unknown code falls back to the server's English `reason`.
 */
export const REASON_KEY: Record<string, string> = {
  'duplicate-name': 'mcpImport.reasonDuplicateName',
  'duplicate-definition': 'mcpImport.reasonDuplicateDefinition',
  'duplicate-in-scan': 'mcpImport.reasonDuplicateInScan',
  'sse-unsupported': 'mcpImport.reasonSseUnsupported',
  'unknown-transport': 'mcpImport.reasonUnknownTransport',
  disabled: 'mcpImport.reasonDisabled',
  incomplete: 'mcpImport.reasonIncomplete',
  'bad-url': 'mcpImport.reasonBadUrl',
};

/** The files that exist, each with its candidates, in the server's order. Files that do not exist are left out. */
export function groupCandidates(scan: McpImportCandidatesResponseDto): McpImportGroup[] {
  return scan.sources
    .filter((s) => s.exists)
    .map((report) => ({
      report,
      candidates: scan.candidates.filter((c) => c.sourceKey === report.sourceKey && c.path === report.path),
    }));
}

/**
 * The starting selection: every new server from the user's own configuration is checked; servers from a project file
 * (which anyone who can commit to the project can change) and every secret copy start unchecked. A file the user
 * already declined starts unchecked too.
 */
export function defaultSelection(groups: McpImportGroup[]): McpImportSelection {
  const selected = new Set<string>();
  for (const group of groups) {
    if (group.report.scope !== 'user' || group.report.decision === 'declined') continue;
    for (const c of group.candidates) if (c.importable) selected.add(c.id);
  }
  return { selected, secrets: new Set<string>() };
}

/** The import request for a selection: only the checked candidates, and secrets only for checked candidates. */
export function buildRequest(selection: McpImportSelection, projectDirectory: string): McpImportRequestDto {
  const candidates = [...selection.selected];
  const includeSecrets = [...selection.secrets].filter((id) => selection.selected.has(id));
  const request: McpImportRequestDto = { candidates, includeSecrets };
  const dir = projectDirectory.trim();
  if (dir) request.projectDirectory = dir;
  return request;
}

/** The environment variables the imported servers read in place of the secrets that were not copied. */
export function referencedVariables(imported: McpImportCandidateDto[], copied: Set<string>): string[] {
  const names = new Set<string>();
  for (const c of imported) {
    if (copied.has(c.id)) continue;
    for (const s of c.secrets) {
      const match = /\$\{([A-Za-z_][A-Za-z0-9_]*)\}/.exec(s.reference);
      if (match) names.add(match[1]);
    }
  }
  return [...names].sort();
}

/** A one-line description of a candidate's server: its command and arguments, or its URL. */
export function candidateDetail(c: McpImportCandidateDto): string {
  const s = c.server;
  if (!s) return '';
  if (s.transport === 'http') return (s.url ?? '').replace(/\/+$/, '') + (s.mcpPath ?? '');
  return [s.command ?? '', ...(s.args ?? [])].join(' ').trim();
}
