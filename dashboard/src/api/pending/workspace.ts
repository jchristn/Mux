/**
 * Typed REST calls and wire types for the workspace page group: sessions, memories, worktrees, background processes,
 * skills, and skill packs (the per-record routes of P4.1, see `git show -s 22cc9db`). Same pattern as core.ts.
 */
import type { Page, PageQuery } from '../../types';
import { ApiError } from '../ApiError';
import type { ApiClient } from '../client';
import type { DeletedCountResponse } from '../types';

const API = '/v3.0/api';
type Query = PageQuery & Record<string, unknown>;
const seg = (value: string) => encodeURIComponent(value);

// ---------- Sessions ----------

/** A session tag: `key:value`. */
export interface SessionTagDto {
  key: string;
  value: string;
}

/** A saved session as listed. */
export interface SessionSummaryDto {
  id: string;
  title: string;
  endpointName: string;
  model: string;
  createdUtc: string;
  updatedUtc: string;
  messageCount: number;
  workingDirectory: string;
  labels?: string[];
  tags?: SessionTagDto[];
}

/** One tool call an assistant message requested. */
export interface SessionToolCallDto {
  id?: string;
  name?: string;
  arguments?: string;
}

/** One message of a saved conversation. */
export interface SessionMessageDto {
  role: string;
  content: string;
  reasoning?: string | null;
  toolCalls?: SessionToolCallDto[] | null;
  toolCallId?: string | null;
}

/** A session with its conversation. */
export interface SessionTranscriptDto {
  id: string;
  title: string;
  endpointName: string;
  model: string;
  workingDirectory: string;
  messages: SessionMessageDto[];
  createdUtc?: string;
  updatedUtc?: string;
  labels?: string[];
  tags?: SessionTagDto[];
}

/** Label and tag edits for `PUT /sessions/{id}/metadata`. */
export interface SessionMetadataPatch {
  addLabels?: string[];
  removeLabels?: string[];
  setTags?: SessionTagDto[];
  removeTagKeys?: string[];
}

/** The full body of `PUT /sessions/{id}` (a replace). */
export interface SessionSaveRequest {
  title?: string | null;
  endpointName: string;
  model: string;
  labels?: string[];
  tags?: SessionTagDto[];
  messages: SessionMessageDto[];
}

export const sessionsApi = {
  list: (client: ApiClient, query: Query = {}) => client.get<Page<SessionSummaryDto>>(API + '/sessions', { query }),
  get: (client: ApiClient, id: string) => client.get<SessionTranscriptDto>(API + '/sessions/' + seg(id)),
  replace: (client: ApiClient, id: string, body: SessionSaveRequest) =>
    client.put<SessionSummaryDto>(API + '/sessions/' + seg(id), body),
  metadata: (client: ApiClient, id: string, patch: SessionMetadataPatch) =>
    client.put<SessionSummaryDto>(API + '/sessions/' + seg(id) + '/metadata', patch),
  remove: (client: ApiClient, id: string) => client.delete<SessionSummaryDto>(API + '/sessions/' + seg(id)),
  removeMany: (client: ApiClient, ids: string[]) =>
    client.post<DeletedCountResponse>(API + '/sessions/delete', { ids }),
  /** The transcript as Markdown or HTML text (the route answers with a file, not JSON). */
  exportText: async (client: ApiClient, id: string, format: 'md' | 'html'): Promise<string> => {
    const response = await client.send(API + '/sessions/' + seg(id) + '/export', { query: { format } });
    const text = await response.text();
    if (response.ok) return text;
    let body: { code?: string; message?: string; requestId?: string } | null = null;
    try {
      body = JSON.parse(text) as { code?: string; message?: string; requestId?: string };
    } catch {
      // Not an ErrorResponse; keep the status.
    }
    throw new ApiError(
      response.status,
      body?.code ?? 'HttpError' + response.status,
      body?.message ?? response.statusText,
      null,
      body,
      body?.requestId ?? response.headers.get('X-Request-Id'),
    );
  },
};

// ---------- Memories ----------

export type MemoryScope = 'project' | 'global';

/** A saved memory. `id` is its slug, unique within its scope. */
export interface MemoryDto {
  id: string;
  name: string;
  scope: MemoryScope;
  description: string;
  content: string;
  createdUtc: string;
  updatedUtc: string;
}

/** Body of `POST /memories`. */
export interface MemorySaveRequest {
  name: string;
  description?: string | null;
  content?: string | null;
  scope?: MemoryScope;
}

/** Body of `PUT /memories/{id}`. */
export interface MemoryUpdateRequest {
  description?: string | null;
  content?: string | null;
}

/** Where the project scope resolves and whether memory is on. */
export interface MemorySettingsDto {
  workingDirectory: string;
  projectKey: string;
  enabled: boolean;
}

export const memoriesApi = {
  list: (client: ApiClient, query: Query = {}) => client.get<Page<MemoryDto>>(API + '/memories', { query }),
  get: (client: ApiClient, id: string, scope: MemoryScope) =>
    client.get<MemoryDto>(API + '/memories/' + seg(id), { query: { scope } }),
  create: (client: ApiClient, body: MemorySaveRequest) => client.post<MemoryDto>(API + '/memories', body),
  replace: (client: ApiClient, id: string, scope: MemoryScope, body: MemoryUpdateRequest) =>
    client.put<MemoryDto>(API + '/memories/' + seg(id), body, { query: { scope } }),
  remove: (client: ApiClient, id: string, scope: MemoryScope) =>
    client.delete<MemoryDto>(API + '/memories/' + seg(id), undefined, { query: { scope } }),
  settings: (client: ApiClient) => client.get<MemorySettingsDto>(API + '/memories/settings'),
};

// ---------- Worktrees ----------

/** A mux worktree (`.git/mux-worktrees/<name>`). */
export interface WorktreeDto {
  name: string;
  path: string;
  branch: string;
  head: string;
  baseCommit: string;
  kind: string;
  createdUtc: string | null;
  exists: boolean;
  dirty: boolean;
  commitsAhead: number;
}

export interface WorktreePruneResponse {
  pruned: string[];
  count: number;
}

export const worktreesApi = {
  list: (client: ApiClient, query: Query = {}) => client.get<Page<WorktreeDto>>(API + '/worktrees', { query }),
  get: (client: ApiClient, name: string) => client.get<WorktreeDto>(API + '/worktrees/' + seg(name)),
  remove: (client: ApiClient, name: string, options: { force?: boolean; keepBranch?: boolean } = {}) =>
    client.delete<WorktreeDto>(API + '/worktrees/' + seg(name), undefined, {
      query: { force: options.force || undefined, keepBranch: options.keepBranch || undefined },
    }),
  prune: (client: ApiClient) => client.post<WorktreePruneResponse>(API + '/worktrees/prune'),
};

// ---------- Processes ----------

/** A background process mux started. */
export interface ProcessDto {
  id: string;
  name: string;
  command: string;
  workingDirectory: string;
  processId: number;
  startedUtc: string;
  exitedUtc: string | null;
  running: boolean;
  exitCode: number | null;
  stoppedByUser: boolean;
  outputChars: number;
  unreadChars: number;
}

/** The recent output of a process. */
export interface ProcessOutputDto {
  id: string;
  command: string;
  text: string;
  running: boolean;
  exitCode: number | null;
}

export const processesApi = {
  list: (client: ApiClient, query: Query = {}) => client.get<Page<ProcessDto>>(API + '/processes', { query }),
  get: (client: ApiClient, id: string) => client.get<ProcessDto>(API + '/processes/' + seg(id)),
  output: (client: ApiClient, id: string, chars = 20000) =>
    client.get<ProcessOutputDto>(API + '/processes/' + seg(id) + '/output', { query: { chars } }),
  stop: (client: ApiClient, id: string) => client.post<ProcessOutputDto>(API + '/processes/' + seg(id) + '/stop'),
  stopAll: (client: ApiClient) => client.post<{ stoppedCount: number }>(API + '/processes/stop-all'),
  clearExited: (client: ApiClient) =>
    client.delete<DeletedCountResponse>(API + '/processes', undefined, { query: { state: 'exited' } }),
};

// ---------- Skills and packs ----------

/** A skill. `body` (SKILL.md) is present only on the single-skill route. */
export interface SkillDto {
  id: string;
  name: string;
  title: string;
  description: string;
  enabled: boolean;
  valid: boolean;
  mutating: boolean;
  commands: number;
  errors: string[];
  category: string;
  categoryOverridden: boolean;
  fileCategory: string;
  body?: string | null;
}

/** A category and how many skills use it. */
export interface SkillCategoryCount {
  category: string;
  count: number;
  known: boolean;
}

/** A skill pack from the built-in catalog. `skills` is present only on the single-pack route. */
export interface SkillPackDto {
  id: string;
  title: string;
  description: string;
  category: string;
  source: string;
  license: string;
  skillCount: number;
  installedCount: number;
  skills?: SkillPackSkillDto[];
}

export interface SkillPackSkillDto {
  id: string;
  description: string;
  category: string;
  installed: boolean;
  fileCount: number;
}

export interface SkillPackResultDto {
  pack: string;
  installed: string[];
  removed: string[];
  skipped: string[];
}

export const skillsApi = {
  list: (client: ApiClient, query: Query = {}) => client.get<Page<SkillDto>>(API + '/skills', { query }),
  get: (client: ApiClient, id: string) => client.get<SkillDto>(API + '/skills/' + seg(id)),
  create: (client: ApiClient, name: string, body: string) => client.post<SkillDto>(API + '/skills', { name, body }),
  replace: (client: ApiClient, id: string, body: string) => client.put<SkillDto>(API + '/skills/' + seg(id), { body }),
  remove: (client: ApiClient, id: string) => client.delete<SkillDto>(API + '/skills/' + seg(id)),
  setEnabled: (client: ApiClient, id: string, enabled: boolean) =>
    client.put<SkillDto>(API + '/skills/' + seg(id) + '/enabled', { enabled }),
  /** Set the per-user category override; null or blank clears it. */
  setCategory: (client: ApiClient, id: string, category: string | null) =>
    client.put<SkillDto>(API + '/skills/' + seg(id) + '/category', { category }),
  categories: (client: ApiClient) =>
    client.get<Page<SkillCategoryCount>>(API + '/skill-categories', { query: { pageSize: 1000, sortBy: 'category' } }),
};

export const skillPacksApi = {
  list: (client: ApiClient, query: Query = {}) => client.get<Page<SkillPackDto>>(API + '/skill-packs', { query }),
  get: (client: ApiClient, id: string) => client.get<SkillPackDto>(API + '/skill-packs/' + seg(id)),
  install: (client: ApiClient, id: string, skill?: string, force = false) =>
    client.post<SkillPackResultDto>(API + '/skill-packs/' + seg(id) + '/install', { skill: skill ?? null, force }),
  uninstall: (client: ApiClient, id: string, skill?: string, force = false) =>
    client.post<SkillPackResultDto>(API + '/skill-packs/' + seg(id) + '/uninstall', { skill: skill ?? null, force }),
};
