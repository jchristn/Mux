import { describe, expect, it } from 'vitest';
import type { McpImportCandidateDto, McpImportCandidatesResponseDto, McpImportSourceReport } from '../../api';
import { en } from '../../i18n/catalog/en';
import {
  REASON_KEY,
  buildRequest,
  candidateDetail,
  defaultSelection,
  groupCandidates,
  referencedVariables,
} from './mcpImportModel';

function report(extra: Partial<McpImportSourceReport>): McpImportSourceReport {
  return {
    source: 'cursor',
    sourceName: 'Cursor',
    scope: 'user',
    sourceKey: 'cursor:user',
    path: '/home/u/.cursor/mcp.json',
    exists: true,
    error: null,
    serverCount: 0,
    importableCount: 0,
    decision: null,
    decidedUtc: null,
    ...extra,
  };
}

function candidate(extra: Partial<McpImportCandidateDto>): McpImportCandidateDto {
  return {
    id: 'cursor:user:fs',
    source: 'cursor',
    sourceName: 'Cursor',
    scope: 'user',
    sourceKey: 'cursor:user',
    path: '/home/u/.cursor/mcp.json',
    name: 'fs',
    status: 'new',
    reasonCode: null,
    reason: null,
    importable: true,
    warnings: [],
    secrets: [],
    server: {
      name: 'fs',
      transport: 'stdio',
      command: 'npx',
      args: ['-y', 'server-fs'],
      env: [],
      authType: 'none',
      authSecretSet: false,
    } as never,
    ...extra,
  };
}

const project = report({ scope: 'project', sourceKey: 'cursor:project', path: '/repo/.cursor/mcp.json' });
const missing = report({ source: 'codex', sourceKey: 'codex:user', path: '/home/u/.codex/config.toml', exists: false });

const scan: McpImportCandidatesResponseDto = {
  projectDirectory: '/repo',
  sources: [report({}), missing, project],
  candidates: [
    candidate({}),
    candidate({
      id: 'cursor:user:dup',
      name: 'dup',
      status: 'duplicate',
      reasonCode: 'duplicate-name',
      importable: false,
    }),
    candidate({
      id: 'cursor:project:repo',
      name: 'repo',
      scope: 'project',
      sourceKey: 'cursor:project',
      path: '/repo/.cursor/mcp.json',
    }),
  ],
};

describe('mcpImportModel', () => {
  it('groups candidates by the file they came from and drops files that do not exist', () => {
    const groups = groupCandidates(scan);
    expect(groups.map((g) => g.report.sourceKey)).toEqual(['cursor:user', 'cursor:project']);
    expect(groups[0].candidates.map((c) => c.name)).toEqual(['fs', 'dup']);
    expect(groups[1].candidates.map((c) => c.name)).toEqual(['repo']);
  });

  it('checks new user servers by default, never project servers, skipped servers, or secret copies', () => {
    const selection = defaultSelection(groupCandidates(scan));
    expect([...selection.selected]).toEqual(['cursor:user:fs']);
    expect(selection.secrets.size).toBe(0);
  });

  it('leaves a file the user declined before unchecked', () => {
    const declined = { ...scan, sources: [report({ decision: 'declined' })] };
    expect(defaultSelection(groupCandidates(declined)).selected.size).toBe(0);
  });

  it('builds a request with secrets only for checked candidates and a trimmed project directory', () => {
    const request = buildRequest({ selected: new Set(['a', 'b']), secrets: new Set(['b', 'c']) }, '  /repo  ');
    expect(request).toEqual({ candidates: ['a', 'b'], includeSecrets: ['b'], projectDirectory: '/repo' });
    expect(buildRequest({ selected: new Set(['a']), secrets: new Set() }, ' ')).toEqual({
      candidates: ['a'],
      includeSecrets: [],
    });
  });

  it('lists the variables to set for secrets that were not copied', () => {
    const imported = [
      candidate({ id: 'x', secrets: [{ field: 'env', key: 'GITHUB_TOKEN', reference: '${GITHUB_TOKEN}' }] }),
      candidate({
        id: 'y',
        secrets: [{ field: 'header', key: 'Authorization', reference: 'Bearer ${MUX_MCP_Y_TOKEN}' }],
      }),
      candidate({ id: 'z', secrets: [{ field: 'env', key: 'COPIED', reference: '${COPIED}' }] }),
    ];
    expect(referencedVariables(imported, new Set(['z']))).toEqual(['GITHUB_TOKEN', 'MUX_MCP_Y_TOKEN']);
  });

  it('describes stdio and http servers on one line', () => {
    expect(candidateDetail(candidate({}))).toBe('npx -y server-fs');
    expect(
      candidateDetail(
        candidate({
          server: { transport: 'http', url: 'https://mcp.example.com/', mcpPath: '/mcp', args: [] } as never,
        }),
      ),
    ).toBe('https://mcp.example.com/mcp');
    expect(candidateDetail(candidate({ server: undefined }))).toBe('');
  });

  it('has a catalog string for every reason code the server sends', () => {
    const codes = [
      'duplicate-name',
      'duplicate-definition',
      'duplicate-in-scan',
      'sse-unsupported',
      'unknown-transport',
      'disabled',
      'incomplete',
      'bad-url',
    ];
    for (const code of codes) {
      const key = REASON_KEY[code].split('.')[1] as keyof typeof en.mcpImport;
      expect(en.mcpImport[key]).toBeTruthy();
    }
  });
});
