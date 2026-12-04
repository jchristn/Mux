/**
 * Typed REST calls and wire types for the chat page: the streaming chat run, tool approvals, ask_user answers, skill
 * expansion, @ file completion, file context blocks, and the session transcript the page resumes.
 */
import type { Page, PageQuery } from '../../types';
import type { ApiClient } from '../client';
import type { CustomCommandDto } from '../types';

const API = '/v3.0/api';
const seg = (value: string) => encodeURIComponent(value);

/** One tool call an assistant message asked for (`ChatToolCallDto`). */
export interface ChatToolCallDto {
  id: string;
  name: string;
  arguments: string;
  thoughtSignature?: string | null;
}

/** Timing and tokens of one completed turn (`ChatStats`). */
export interface ChatStats {
  ttftMs: number;
  streamingMs: number;
  totalMs: number;
  inputTokens: number;
  outputTokens: number;
  totalTokens: number;
}

/** A transcript message, as the session routes return it and the chat stream accepts it (`ChatMessageDto`). */
export interface ChatMessageDto {
  role: string;
  content: string;
  reasoning?: string | null;
  providerState?: unknown;
  displayOnly?: boolean;
  model?: string | null;
  stats?: ChatStats | null;
  toolCalls?: ChatToolCallDto[] | null;
  toolCallId?: string | null;
}

/** The body of `POST /v3.0/api/chat/stream` (`ChatRequest`). */
export interface ChatStreamRequest {
  endpoint: string;
  id?: string;
  workingDirectory?: string | null;
  messages: ChatMessageDto[];
  planMode?: boolean;
  autoApproveTools?: boolean;
  askUser?: boolean;
}

/** What this caller may do about tool approvals (`GET /chat/capabilities`). */
export interface ChatCapabilities {
  toolApprovals: boolean;
  autoApproveTools: boolean;
  relayed: boolean;
  /** Empty, `remote_approval_off`, or `read_only`. */
  reason: string;
}

/** A saved conversation with its transcript (`GET /sessions/{id}`). */
export interface SessionDetailDto {
  id: string;
  title: string;
  endpointName: string;
  model: string;
  workingDirectory: string;
  messages: ChatMessageDto[];
}

/** One saved conversation in the list (`SessionSummary`). */
export interface ChatSessionSummary {
  id: string;
  title: string;
  endpointName: string;
  model: string;
  createdUtc: string;
  updatedUtc: string;
  messageCount: number;
  workingDirectory: string;
}

/** `POST /skills/expand` reply. */
export interface SkillExpandResponse {
  matched: boolean;
  skill: string;
  arguments: string;
  prompt: string;
  isPlaybook: boolean;
}

/** `GET /files/complete` reply. */
export interface FileCompletionDto {
  workingDirectory: string;
  prefix: string;
  paths: string[];
  mentions: string[];
}

/** `POST /context/file` reply. */
export interface FileContextResponse {
  text: string;
  mode: string;
  inlined: boolean;
  outlineEntryCount: number;
  fromCache: boolean;
}

/** The fields of a skill the slash completion needs. */
export interface ChatSkillDto {
  id: string;
  name: string;
  description: string;
  enabled: boolean;
  valid: boolean;
}

export const chatApi = {
  capabilities: (client: ApiClient) => client.get<ChatCapabilities>(API + '/chat/capabilities'),
  /** Start a streaming run; the caller reads the event stream from the Response. Non-2xx statuses are returned too. */
  stream: (client: ApiClient, body: ChatStreamRequest, signal: AbortSignal) =>
    client.send(API + '/chat/stream', {
      method: 'POST',
      body,
      signal,
      headers: { Accept: 'text/event-stream' },
    }),
  approve: (client: ApiClient, runId: string, toolCallId: string, decision: 'y' | 'always' | 'n') =>
    client.post<unknown>(API + '/runs/' + seg(runId) + '/approvals/' + seg(toolCallId), {
      runId,
      toolCallId,
      decision,
    }),
  answer: (
    client: ApiClient,
    runId: string,
    questionId: string,
    answer: { answers: string[]; other?: string | null; skip?: boolean },
  ) =>
    client.post<unknown>(API + '/runs/' + seg(runId) + '/questions/' + seg(questionId) + '/answer', {
      runId,
      questionId,
      ...answer,
    }),
  cancel: (client: ApiClient, runId: string) => client.post<unknown>(API + '/runs/' + seg(runId) + '/cancel'),
  session: (client: ApiClient, id: string) => client.get<SessionDetailDto>(API + '/sessions/' + seg(id)),
  recentSessions: (client: ApiClient, query: PageQuery = {}) =>
    client.get<Page<ChatSessionSummary>>(API + '/sessions', { query }),
  compact: (client: ApiClient, id: string, endpoint?: string) =>
    client.post<unknown>(API + '/sessions/' + seg(id) + '/compact', endpoint ? { endpoint } : {}),
  expandSkill: (client: ApiClient, input: string, workingDirectory?: string | null) =>
    client.post<SkillExpandResponse>(API + '/skills/expand', { input, workingDirectory: workingDirectory || null }),
  skills: (client: ApiClient) =>
    client.get<Page<ChatSkillDto>>(API + '/skills', { query: { enabled: true, pageSize: 100 } }),
  commands: (client: ApiClient) =>
    client.get<Page<CustomCommandDto>>(API + '/commands', { query: { pageSize: 100 } }),
  completeFiles: (client: ApiClient, prefix: string, workingDirectory?: string | null, signal?: AbortSignal) =>
    client.get<FileCompletionDto>(API + '/files/complete', {
      query: { prefix, workingDirectory: workingDirectory || undefined, max: 12 },
      signal,
    }),
  fileContext: (client: ApiClient, path: string, content: string, endpointName?: string) =>
    client.post<FileContextResponse>(API + '/context/file', { path, content, endpointName: endpointName || undefined }),
};
